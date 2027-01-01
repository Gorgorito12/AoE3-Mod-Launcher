using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
// The verify result now lives in the testable VerifyService; alias keeps the
// many existing `VerifyResult` references in this file unchanged.
using VerifyResult = WarsOfLibertyLauncher.Services.VerifyService.VerifyResult;

namespace WarsOfLibertyLauncher;

public partial class MainWindow : Window
{
    private readonly LauncherConfig _config;
    // Not readonly — mod switching swaps this for a new instance bound to
    // the chosen profile so we don't have to restart the whole process.
    private UpdateService _updateService;
    private readonly InstallerService _installerService;
    // Steam-style notification bell backing store. Constructed once per run
    // from the loaded config (persisted history) and fed by the update /
    // translation detection hooks. Wired to the tray toast + bell pulse.
    private NotificationCenter _notifications = null!;
    /// <summary>
    /// v1.0 multiplayer state. Constructed once per launcher run and
    /// attached to the Multiplayer tab UserControl. Disposed on window
    /// close so the WebSocket and ZeroTier auth resources are released
    /// even if the process is kept alive in the tray.
    /// </summary>
    private readonly Services.Multiplayer.MultiplayerSession _multiplayerSession;
    private List<DownloadInfo> _pendingDownloads = new();
    private CancellationTokenSource? _cts;
    private FolderCloneService? _cloneService;

    /// <summary>
    /// The native installer of the operation in flight, so Pause reaches its download and its
    /// overlay loop. Pause used to set only the legacy services' flags, which install and repair
    /// no longer use — so the button did nothing during the long phases.
    /// </summary>
    private NativeInstallService? _activeNativeInstaller;
    private bool _isBusy;
    // True when _isBusy is held by a read-only CheckAsync (background
    // refresh, no install / download / uninstall). Mod-switch pre-flight
    // ignores this kind of busy so the user can keep clicking mods without
    // the "operation in progress" popup.
    private bool _isCheckOnly;

    // ---- Background-operation ownership ----
    // A long op (install/update/repair/verify/uninstall) runs on ONE mod, but the user may
    // switch to VIEW/PLAY another installed mod while it runs. _operatingModId names the mod
    // the live op belongs to (null when idle); the button-gate + progress strip key off
    // whether the DISPLAYED mod is that one. _operatingCts is the op's OWN cancellation token
    // (separate from _cts, which a mod-switch's CheckAsync reassigns) so Pause/Cancel and a
    // switch never cross-cancel. Still ONE op at a time (each flow guards on _isBusy).
    private string? _operatingModId;
    // The specific install FOLDER the live op targets (a copy install writes a NEW folder,
    // not the active copy). Lets the gate keep a DIFFERENT already-installed copy of the SAME
    // mod playable while a new copy installs. Set with _operatingModId; see DisplayedModIsOperating.
    private string? _operatingInstallPath;
    private CancellationTokenSource? _operatingCts;
    // True only while a LONG, decoupled op (install / update) runs — those capture their
    // service/downloads/token locally, so the user may switch to another installed mod and
    // play it while they run in the background. The shorter ops (repair / verify / uninstall)
    // re-read _updateService, so a switch during them is blocked. Cleared when any op ends.
    private bool _operationIsBackgroundable;

    private bool _modIsInstalled = true;  // false when no valid install detected
    // Cached result of GameLauncher.FindAoe3Install — the full registry +
    // VDF + all-drive scan can be 50-150ms on machines where AoE3 isn't
    // installed at all, which RefreshStatusCard (called on every mod
    // switch) was paying every single time. AoE3 doesn't install/uninstall
    // while the launcher is open, so a per-session cache is safe; we
    // invalidate it whenever the user manually picks a path or an install
    // flow completes.
    private bool? _aoe3DetectedCache;

    // Per-mod cache of the last successful CheckAsync result. Lets the
    // second-and-subsequent visits to a mod in the same session replay
    // the saved manifest / pending-downloads / version data synchronously
    // instead of paying the 1-2 second network round-trip every time.
    // Invalidated on install / uninstall / update so a state-changing
    // action forces a fresh check next time the user lands on that mod.
    private readonly Dictionary<string, UpdateService.CheckResult> _checkResultCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Counts every invalidation of <see cref="_checkResultCache"/>. A check made ahead
    /// of time (<see cref="PrefetchInstalledChecksAsync"/>) keeps its answer only when this did
    /// not move while it ran: an install, update or uninstall in between would otherwise leave
    /// the answer from before it in the cache.</summary>
    private int _checkCacheEpoch;
    private bool _checkPrefetchStarted;

    private void ForgetCheckResult(string modId)
    {
        _checkResultCache.Remove(modId);
        _installedMemo.Remove(modId);
        _checkCacheEpoch++;
    }
    private bool _isPaused;
    private bool _warnedAboutBrokenInstall;
    private bool _isGameRunning;
    private DispatcherTimer? _gameMonitorTimer;

    // --- Live catalog/asset refresh (so a catalog edit shows up without a
    // restart). The periodic timer revalidates the active mod's images every
    // 5 min (cheap raw ETag GETs); window focus + the Workshop "Actualizar"
    // button revalidate ALL mods; the catalog manifest re-fetch (one rate-
    // limited GitHub API call) is throttled to ≥5 min so polling can't burn
    // the 60/h budget. See RevalidateVisibleAssetsAsync.
    private DispatcherTimer? _catalogPollTimer;
    private int _pollTickCount;

    // Background lobby-creation notifier: polls /lobbies (a process-wide, tab-
    // independent DispatcherTimer) and fires a Windows notification when a NEW
    // room appears for a mod the user has installed. `_knownLobbyIds` is the
    // session's seen-set; the first tick seeds it silently (baseline) so
    // existing rooms don't flood. See docs/reference/forensic-notes-core.md.
    private DispatcherTimer? _lobbyNotifyTimer;
    private readonly HashSet<string> _knownLobbyIds = new(StringComparer.Ordinal);
    private bool _lobbyBaselineSeeded;
    /// <summary>
    /// Seeded at CONSTRUCTION, for the same reason as <see cref="_lastCatalogRefreshUtc"/> below:
    /// WPF raises <c>Activated</c> before <c>Loaded</c>, so with <c>MinValue</c> here the window's
    /// own first activation cleared every per-session asset guard and re-ran the whole asset pass
    /// for every mod — conditional GETs, then a repaint of each list per image — seconds after the
    /// startup pass had done exactly that, and while the first tab was still laying out.
    /// </summary>
    private DateTime _lastFocusRevalidateUtc = DateTime.UtcNow;

    /// <summary>
    /// Seeded at CONSTRUCTION, and it has to be here rather than in a handler.
    ///
    /// <para>The startup catalog fetch is deliberately unforced, so with a fresh cache it costs
    /// nothing — but <c>MaybeForceCatalogRefreshAsync</c> hangs off <c>Activated</c>, and WPF raises
    /// <c>Activated</c> BEFORE <c>Loaded</c> (<c>SourceInitialized → Activated → Loaded →
    /// ContentRendered</c>). A seed written anywhere in the <c>Loaded</c> handler therefore loses
    /// the very race it exists to win, and every launch FORCED a full catalog re-download: an API
    /// listing plus five manifests, whose continuations then land on the UI thread while the first
    /// tab is still laying itself out. That was measured, tried in the Loaded handler, and observed
    /// to still happen — a field initialiser is the only place that is reliably early enough.</para>
    /// </summary>
    private DateTime _lastCatalogRefreshUtc = DateTime.UtcNow;
    private bool _revalidateInFlight;

    /// <summary>
    /// Current install phase. Drives both the breadcrumb visual and the
    /// speed-label text (so "5 MB/s" gets prefixed with "Download" during
    /// the download phase but "Copy" during the clone phase).
    /// </summary>
    private InstallPhase _currentInstallPhase = InstallPhase.None;

    /// <summary>
    /// Current update sub-phase (Download / Verify / Apply). Drives the
    /// 3-dot mini-breadcrumb in the update overlay AND the speed label.
    /// </summary>
    private UpdatePhase _currentUpdatePhase = UpdatePhase.None;

    /// <summary>
    /// Last fetched translations index. Cached for the lifetime of the
    /// launcher session so we don't re-fetch every time the user opens
    /// the gear menu. Invalidated by clicking "Actualizar lista".
    /// </summary>
    private TranslationIndex? _cachedTranslationIndex;

    public MainWindow()
    {
        InitializeComponent();
        StatusCardControl.BrowseAoE3Click += BrowseAoE3Button_Click;
        ProgressPanelControl.PauseButton.Click += PauseButton_Click;
        ProgressPanelControl.CancelButton.Click += CancelButton_Click;
        ProgressPanelControl.ProgressActionRetry.Click += ProgressActionRetry_Click;
        MainTabsControl.TabNoticias.Click += TabNoticias_Click;
        MainTabsControl.TabChangelog.Click += TabChangelog_Click;
        MainTabsControl.TabAyuda.Click += TabAyuda_Click;
        // v0.9 mod browser: card clicks open the detail panel inside the
        // UserControl; OpenWebsiteRequested opens the mod's official URL in the
        // default browser. Per-mod install/update/uninstall/repair/play/switch
        // actions live on the Dashboard now (PLAY state machine + gear menu) —
        // the Workshop only browses + toggles "my mods" (Add/RemoveFromCollection
        // below), so the old typed action events were removed.
        ModsBrowserView.OpenWebsiteRequested += ModsBrowserView_OpenWebsiteRequested;
        ModsBrowserView.RefreshCatalogRequested += ModsBrowserView_RefreshCatalogRequested;
        ModsBrowserView.PublishRequested += ModsBrowserView_PublishRequested;
        // Workshop redesign: per-row "Add to my mods" / "Remove from
        // my mods" toggle. Replaces the old install/update/repair
        // dispatch on the Workshop — those flows now live on the
        // Dashboard (PLAY state machine + gear menu).  
        ModsBrowserView.OpenInLibraryRequested += ModsBrowserView_OpenInLibraryRequested;
        ModsBrowserView.RemoveLocalModRequested += (_, p) => RemoveLocalMod(p);
        ModsBrowserView.AddToCollectionRequested += ModsBrowserView_AddToCollectionRequested;
        ModsBrowserView.RemoveFromCollectionRequested += ModsBrowserView_RemoveFromCollectionRequested;
        // Lazily fetch a mod's gallery screenshots when its detail panel opens.
        ModsBrowserView.ScreenshotRequester = p => _ = EnsureScreenshotsAsync(p);
        // (RightClicked subscription removed — right-click on Workshop
        // rows no longer does anything. Per-mod admin actions live in
        // the dashboard gear button now.)
        ActionPanelControl.PlayButton.Click += PlayButton_Click;
        ActionPanelControl.StopButton.Click += StopButton_Click;
        ActionPanelControl.UpdateButton.Click += UpdateButton_Click;
        ActionPanelControl.MoreButton.Click += MoreButton_Click;
        ActionPanelControl.OpenFolderButton.Click += OpenFolderButton_Click;
        ActionPanelControl.MenuOpenAoE3Folder.Click += MenuOpenAoE3Folder_Click;
        ActionPanelControl.MenuSelectModFolder.Click += MenuSelectModFolder_Click;
        ActionPanelControl.MenuSelectAoE3Folder.Click += MenuSelectAoE3Folder_Click;
        ActionPanelControl.MenuOpenUserDataFolder.Click += MenuOpenUserDataFolder_Click;
        ActionPanelControl.MenuCreateBackupNow.Click += MenuCreateBackupNow_Click;
        ActionPanelControl.MenuRestoreUserData.Click += MenuRestoreUserData_Click;
        ActionPanelControl.MenuCheckForUpdates.Click += MenuCheckForUpdates_Click;
        ActionPanelControl.MenuRepairInstall.Click += MenuRepairInstall_Click;
        ActionPanelControl.MenuInstallAnotherCopy.Click += MenuInstallAnotherCopy_Click;
        ActionPanelControl.MenuVerifyFiles.Click += MenuVerifyFiles_Click;
        ActionPanelControl.MenuViewLogs.Click += MenuViewLogs_Click;
        ActionPanelControl.UninstallMenuItem.Click += UninstallMenuItem_Click;

        // Title-bar minimize/maximize/restore/close + the maximize-glyph
        // sync are now owned by the shared controls:TitleBar in Row 0.

        // Drive the rotating-hero crossfade only while the dashboard is actually
        // on screen — stop the timer when another tab is shown, resume on return.
        PlayView.IsVisibleChanged += (_, __) => UpdateHeroRotationTimer();
        // A minimized window keeps its content's IsVisible: it went on decoding a picture every 7 s.
        StateChanged += (_, __) => UpdateHeroRotationTimer();
        // Publish the general content factor (reference = the default content
        // footprint, so a default-sized window resolves to 1.0) for the code-
        // built brand / mod-switch popups, which live in their own top-level
        // visual tree and can't ride a content-root transform.
        UiScale.Track(ContentHost, 1100, 530);

        // The running binary's own tag. Read ONCE into the chip rather than bound:
        // CurrentInformationalTag walks the assembly's custom attributes on every
        // read. It always carries its own "v" — do not prefix another — and it is
        // the only source that survives a WoL-style letter suffix (v1.0.5a), which
        // the numeric AssemblyVersion physically cannot hold.
        VersionChipText.Text = LauncherUpdateService.CurrentInformationalTag;

        // No Reset() here any more: App.OnStartup rotates the log before it does anything,
        // so the mutex verdict, the redirect self-heal and a whole unattended self-update land
        // in the file this session is about instead of the previous one's.
        DiagnosticLog.Write("MainWindow initialized.");
        DiagnosticLog.Milestone("MainWindow constructed");
        DiagnosticLog.WatchLayoutOf(this);
        DiagnosticLog.LayoutStormWatched = () =>
            Application.Current?.Windows.OfType<Window>().Any(w => w.IsActive) == true
            && IsVisible && WindowState != WindowState.Minimized;
        DiagnosticLog.LayoutStormContext = () =>
            $"window {(IsVisible ? "shown" : "hidden")} ({WindowState}), tab {_activeTopTab}"
            + (MultiplayerView?.DescribeForStormLog() is { Length: > 0 } mp ? ", " + mp : "");
        // Re-stated here, not merely logged where it is decided. The text size is resolved in
        // App.OnStartup, which runs BEFORE this constructor rotates the log — so the line it
        // writes lands in launcher-debug.prev.log and is missing from the session a bundle is
        // actually about. "The text is the wrong size" arrives with a screenshot and nothing
        // else, and every input to the answer is in this line.
        DiagnosticLog.Write(App.DescribeTextScale());

        // Who is running this, and who is signed in. Written on EVERY launch, including the
        // ordinary case where they match — "they match" is the answer that rules out a whole
        // class of split-data reports, and until this line existed a diagnostic bundle could
        // not tell "two Windows accounts" apart from "elevated with someone else's
        // credentials". It sits above the Run-key registration below because it explains it.
        _account = RunningAccount.Current();
        DiagnosticLog.Write(RunningAccount.Describe(_account));

        _config = LauncherConfig.Load();

        // "Run in background" is the launcher's recommendation, but the flags are inert on
        // their own — the Settings checkbox reads the REGISTRY, and only
        // StartupRegistrationService writes the Run key. The decision is pure and
        // unit-tested (StartupRegistrationService.PlanStartup); this block only executes it.
        // The marker is what keeps an answer final — see PlanStartup.
        var startupPlan = StartupRegistrationService.PlanStartup(
            _config.BackgroundDefaultSeeded,
            _config.StartWithWindows,
            StartupRegistrationService.IsRegistered());

        // ASK FIRST, and until then do NOTHING. Not Apply(true), which is what this used to
        // do here; not Apply(false) either, because clearing a key is a change too. The
        // question needs a window, so it waits for Loaded — see MaybeAskAboutBackground.
        _askAboutBackground = startupPlan.AskFirst;
        if (!startupPlan.AskFirst)
        {
            ExecuteStartupPlan(startupPlan);
        }

        // Register (or, if the user opted out, clear) the wol-launcher:// deep-link
        // scheme. Re-applied each launch, so a moved .exe self-heals — and pointed at the SAME
        // copy the Run key gets: the installed one when there is a runnable one, else this .exe.
        // It used to follow wherever the user last ran the launcher, so a loose copy in Downloads
        // took the links over from the installed launcher until the next run of the other one.
        if (_config.EnableJoinLinks)
            Services.DeepLinkService.EnsureRegistered(Services.SelfInstallService.ResolveAutoStartExe());
        else Services.DeepLinkService.EnsureUnregistered();

        // Telemetry is opt-in (PRIVACY.md / SignPath Foundation terms):
        // MultiplayerTelemetry defaults to on in-process, but the launcher
        // must collect nothing until the user enables it in Launcher
        // Settings → Privacy. Apply the saved choice at startup;
        // LauncherSettingsDialog re-applies it on Save.
        Services.Multiplayer.MultiplayerTelemetry.Enabled = _config.MultiplayerTelemetryEnabled;
        // What an operation the launcher runs by itself would have shown in a window (MainWindow.AutoUpdateMods.cs).
        Unattended.NoticeSink = ShowUnattendedNotice;

        // Feedback sounds (chat / notification / connection). Apply the saved
        // choice at startup; LauncherSettingsDialog re-applies it on Save.
        Services.SoundService.Enabled = _config.EnableSounds;
        // The download limit in Settings, shared by every download (DownloadThrottle).
        Services.DownloadThrottle.LimitKbps = _config.DownloadLimitKbps;
        // "Do not disturb" also quiets the ambient sounds; re-applied by Settings the same way.
        Services.SoundService.DoNotDisturb = _config.DoNotDisturb;

        // Workshop migration — first launch with the new UserModIds
        // field on an old config. Seed the personal collection from
        // whatever the user already had installed, so the Dashboard's
        // MODS popup doesn't suddenly lose their existing mods. After
        // this seeding, the list only changes via the Workshop's
        // Add/Remove buttons. Detection is "saved per-mod state has a
        // non-empty install path", which is the same signal
        // IsModInstalled / BuildModRowState use. Built-ins are
        // skipped — they're always implicit via IsUserMod() so
        // adding them explicitly would just bloat the JSON.
        if (_config.UserModIds.Count == 0 && _config.Mods.Count > 0)
        {
            bool seeded = false;
            foreach (var kvp in _config.Mods)
            {
                if (!string.IsNullOrEmpty(kvp.Value.InstallPath)
                    && !ModRegistry.IsBuiltIn(kvp.Key))
                {
                    _config.UserModIds.Add(kvp.Key);
                    seeded = true;
                }
            }
            if (seeded)
            {
                DiagnosticLog.Write(
                    $"Workshop migration: seeded UserModIds with {_config.UserModIds.Count} previously-installed mod(s).");
                try { _config.Save(); }
                catch (Exception ex) { DiagnosticLog.Write($"Workshop migration save failed: {ex.Message}"); }
            }
        }

        ApplyStartupLanguage();
        Strings.LanguageChanged += ApplyLanguage;
        RestoreWindowState();
        // Right after the size is known, before anything is drawn: the compact header (design
        // handoff turn 36) is a different first frame, not a correction applied to the wide one.
        InitCompactLayout();

        // Local manifests BEFORE the prime: PrimeFromCache merges immediately, so setting
        // them afterwards would leave a locally-added mod missing from the very first
        // resolution — including the saved-active-mod lookup right below.
        ModRegistry.SetLocalModPaths(_config.LocalCatalogModPaths);

        // Publish the cached catalog BEFORE resolving the saved active mod. Without
        // this, ModRegistry.All is built-ins only at this point, so a saved COMMUNITY
        // mod id doesn't resolve and GetActiveProfile falls back to WoL — and nothing
        // ever reconciles it once the catalog loads a moment later, so the launcher
        // could never open on a community mod. Cache-only: no network here.
        ModRegistry.PrimeFromCache(ModRegistry.ResolveCatalogRepo(_config.ModsCatalogRepo));

        // And follow any rename BEFORE the saved active mod is resolved, for the same
        // reason the prime itself has to come first: GetActiveProfile resolves
        // ActiveModId through the registry, so a mod whose id changed in the catalog
        // would not resolve and the launcher would silently open on WoL — the exact
        // failure the comment above documents. Migrating here also rewrites the saved
        // install path, so the very first probe already looks in the right place.
        _config.ApplyModRenames(ModRegistry.All);

        var activeProfile = _config.GetActiveProfile();
        DiagnosticLog.Write(
            $"Active mod profile: '{activeProfile.Id}' ({activeProfile.DisplayName}).");
        // The fallback used to be completely silent, which is what hid the bug above.
        // If the saved id didn't resolve, say so — the Loaded handler reconciles it
        // once the catalog refresh lands (cold-cache path).
        if (!string.IsNullOrEmpty(_config.ActiveModId)
            && !string.Equals(activeProfile.Id, _config.ActiveModId, StringComparison.OrdinalIgnoreCase))
        {
            DiagnosticLog.Write(
                $"  saved active mod '{_config.ActiveModId}' did NOT resolve (not in the registry " +
                $"yet — catalog cache missing?); opening on '{activeProfile.Id}' for now.");
        }
        DiagnosticLog.Write($"Config loaded. updateInfoUrl={_config.UpdateInfoUrl}");
        DiagnosticLog.Write($"  modInstallPath={_config.GetActiveState().InstallPath}");
        DiagnosticLog.Write($"  gameExecutable={_config.GameExecutable}");
        DiagnosticLog.Write($"  language={_config.Language}");
        // So a support bundle explains "my notifications stopped".
        DiagnosticLog.Write($"  doNotDisturb={_config.DoNotDisturb}");

        _updateService = new UpdateService(_config, activeProfile);
        InitializeLibrary();
        _installerService = new InstallerService();

        // Notification bell (Steam-style). Seeds its history from the persisted
        // config, refreshes the badge on any change, makes the bell noticed
        // when a new item arrives (MainWindow.Bell.cs), and routes new items to the tray toast
        // (which itself no-ops when the user is already looking at the window).
        _notifications = new NotificationCenter(_config);
        _notifications.Changed += (_, _) => Dispatcher.Invoke(RefreshNotificationBadge);
        _notifications.ItemAdded += (_, item) => Dispatcher.Invoke(() =>
        {
            BellHears(item);
            // Audible feedback for any bell notification. Fires once per real add
            // (the NotificationCenter dedups), and — unlike the tray toast — is
            // NOT gated on "user is looking", so the sound plays even in-window.
            // The ding for NEWS is ambient ("Do not disturb" quiets it with the balloon);
            // the success tone of the player's own install or update is not.
            var sound = SoundForNotification(item.Kind);
            Services.SoundService.Play(sound, ambient: sound != Services.SoundService.SoundKind.Success);
        });
        _notifications.ToastRequested += (title, body) => Dispatcher.Invoke(() => ShowToast(title, body));
        NotificationBellButton.ToolTipOpening += (_, _) => NotifToolTip.Content = BellTooltipText();
        InitializeNotificationPanel();
        InitializeBell();
        RefreshNotificationLabels();
        RefreshNotificationBadge();

        // v1.0 multiplayer. The session restores a saved JWT from config
        // if it's still valid; otherwise it stays in SignedOut and the
        // Multiplayer tab shows the sign-in gate. The hashing callback
        // points at ModHashService — kept as a delegate so the
        // UserControl doesn't need a direct dependency on the service.
        // Startup marks: the stretch between "MainWindow constructed" and "window shown" was
        // 3.3 s on a player's laptop with nothing in the log to say where it went.
        DiagnosticLog.Milestone("multiplayer tab attaching");
        _multiplayerSession = new Services.Multiplayer.MultiplayerSession(_config);
        MultiplayerView.Attach(
            _multiplayerSession,
            () => _config.GetActiveProfile(),
            async profile =>
            {
                var installPath = _config.GetState(profile.Id).InstallPath;
                // The stock Age of Empires III profile is detect-only — it has
                // no saved install path because the launcher never installed
                // it. Resolve it from the detected AoE3 install so it can still
                // be fingerprinted for the version-parity check when hosting /
                // joining a stock-game lobby.
                if (string.IsNullOrEmpty(installPath) && profile.IsStockGame)
                    installPath = GameLauncher.FindAoe3InstallRoot(_config);
                if (string.IsNullOrEmpty(installPath))
                    throw new InvalidOperationException(
                        "The active mod is not installed on this PC. Install it before joining or hosting.");
                // On the thread pool: create, join and the mod selection all wait on this from the UI
                // thread, and everything before the hash's first await — the probe, the opens, the
                // antivirus scan of each open — would otherwise run there. The install path is
                // resolved above, on the UI thread, because it reads the config.
                var fp = await Task.Run(() => Services.Multiplayer.ModHashService.FingerprintAsync(profile, installPath));
                return fp.CombinedHash;
            },
            // Launch callback wired through to GameLauncher.LaunchAndWatch.
            // We expose the watched variant (vs Launch) so the multiplayer
            // flow can subscribe to Process.Exited for the post-game
            // replay/match flow. Returns null when GameLauncher can't
            // resolve the .exe, mirroring its existing FileNotFoundException
            // behaviour without leaking the exception up to UI code.
            //
            // The flag set itself is built by MultiplayerTab — it knows
            // whether we're hosting vs joining and what the virtual-LAN
            // IP allocator handed out for the current user. We just
            // plumb the resulting string through to GameLauncher.
            //
            // Real flag inventory (verified by string-searching the
            // age3y.exe binary; lowercase variants like +nointro / +mp /
            // +hostmpgame / +joinIPaddr do NOT exist — that's why the
            // earlier attempts silently no-op'd):
            //   +noIntroCinematics  — skip intro cinematics
            //   +disableESOProfile  — skip the long ESO login dialog
            //   +dontDetectNAT      — skip NAT probing delay
            //   +xres / +yres       — force resolution (unused here)
            (profile, onExited, extraArgs) =>
            {
                try
                {
                    var installPath = _config.GetState(profile.Id).InstallPath;
                    // Stock AoE3 is detect-only (no saved path) — resolve it from
                    // the detected install so the launch points at the real game,
                    // mirroring the fingerprint callback above.
                    if (string.IsNullOrEmpty(installPath) && profile.IsStockGame)
                        installPath = GameLauncher.FindAoe3InstallRoot(_config);
                    // trustConfigCache:false — the room's mod may differ from the
                    // active dashboard mod, and both AoE3 and WoL ship age3y.exe,
                    // so the global GameExecutable cache (the active mod's) would
                    // launch the WRONG game (hosted a WoL room while AoE3 active →
                    // it opened AoE3). Resolve purely from this room mod's folder
                    // and don't write the result back to the shared cache.
                    // The exit is reported through onExited by GameLauncher, whichever signal
                    // gets there first — the wrapper below only adds what MainWindow owns.
                    var launch = GameLauncher.LaunchAndWatch(
                        _config, installPath, profile,
                        (s, e) =>
                        {
                            onExited(s, e);
                            // AFTER the multiplayer handler, never before: that is what defers
                            // the modal until the game is closed, so it cannot steal focus from
                            // an AoE3 that is still on screen. Same rule the dashboard follows.
                            Dispatcher.InvokeAsync(OfferPendingCompatLayerFix);
                        },
                        extraArgs: extraArgs, trustConfigCache: false);

                    // Windows demanded admin for this exe, which on AoE3 means a compatibility
                    // layer the player can remove in one click. Until now that offer hung off
                    // the DASHBOARD's exit handling only, so somebody who just plays multiplayer
                    // paid the UAC prompt every single launch — and silently lost the
                    // re-parenting and the exit watcher with it — and was never told there was
                    // anything to fix.
                    if (launch.NeededElevation) _pendingCompatLayerExe = launch.ExePath;

                    // Record the ROOM's mod as last played — that's the game that
                    // actually started, which needn't be the mod on the dashboard.
                    // Only the play stamp: deliberately NOT ActiveModId, or a
                    // multiplayer match would yank the dashboard to another mod
                    // mid-session (and desync _updateService from the config).
                    if (!launch.Failed) MarkModPlayed(profile.Id);
                    return launch;
                }
                catch (Services.GameLaunchCancelledException cancelled)
                {
                    // Declining the prompt is a DECISION, not a failure — the same rule the
                    // dashboard already follows. It used to fall into the catch below and vanish
                    // into a log line, so saying "no" to UAC in multiplayer did nothing visible
                    // at all. Arm the offer that removes the reason the prompt appeared.
                    DiagnosticLog.Write(
                        "MultiplayerTab launch hook: the user declined the elevation prompt.");
                    _pendingCompatLayerExe = cancelled.ExePath;
                    Dispatcher.InvokeAsync(OfferPendingCompatLayerFix);
                    return default;
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"MultiplayerTab launch hook: {ex.Message}");
                    return default;
                }
            },
            // Switch-active-mod hook. Used by the multiplayer join
            // flow when the user clicks Join on a room whose mod
            // doesn't match the current active profile: instead of
            // forcing them to navigate to the Play tab and switch
            // by hand, we run the exact same LoadModProfile path
            // here. Returns true on success / no-op when already
            // active; false when LoadModProfile bailed (e.g. install
            // currently in progress).
            switchActiveMod: target =>
            {
                try
                {
                    if (string.Equals(_updateService.Profile.Id, target.Id, StringComparison.OrdinalIgnoreCase))
                        return true;
                    LoadModProfile(target);
                    // LoadModProfile is async-void and updates the
                    // active profile synchronously on the UI thread
                    // before kicking off the background CheckAsync,
                    // so by the time we return the new mod is the
                    // active one as far as the multiplayer flow can
                    // tell.
                    return string.Equals(_updateService.Profile.Id, target.Id, StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"MultiplayerTab switchActiveMod hook: {ex.Message}");
                    return false;
                }
            },
            // Pass the config through so the Radmin assistant overlay
            // can honour the user's Mode preference + flip the
            // "don't show again" flag from inside the overlay.
            config: _config,
            // Rotate the active install copy from the create-room copy picker.
            // Multiplayer launches / fingerprints the ACTIVE copy, so choosing a
            // copy there is exactly an active-copy switch (single source of truth).
            switchActiveCopy: installId => SwitchActiveInstallAsync(installId),
            // Show an in-app toast (new-room / invite notifications) over any tab,
            // with an OS tray-balloon fallback when the window isn't visible.
            showAppToast: opts => ShowAppToast(opts),
            // Real-time "new room" push over /global/ws — routed here so it shares
            // the room dedup + tab/subtab dots with the 90 s fallback poll.
            onNewRoomFromWs: OnNewRoomFromWs,
            onMatchRated: OnMatchRatedFromWs,
            onRatingRefund: OnRatingRefund,
            // The server refused this build from multiplayer. Offering the update is the only
            // thing the player can do about it, and the gold pill may not even be up yet — the
            // self-update check is gated on CheckUpdatesOnStartup and runs on its own schedule.
            onLauncherTooOld: OnLauncherRefusedByServer,
            setConnectionChip: SetConnectionChip,
            setAccountChip: SetAccountChip,
            // The update button on the multiplayer gate is the gold pill by another name.
            onUpdateRequested: () => LauncherUpdatePill_Click(this, new RoutedEventArgs()),
            openModInLibrary: profile => ModsBrowserView_OpenInLibraryRequested(this, profile),
            setTournamentBackdrop: SetTournamentBackdrop,
            openModSettings: (profile, section) =>
            {
                OpenModPropertiesDialog(profile);
                _modPropertiesDialog?.ShowTabNamed(section);
            },
            // An invite's Join (and the quick match's "see room") can be pressed on the DESKTOP
            // card, with this window minimised or in the tray: show it first, on Multiplayer.
            bringMultiplayerToFront: () =>
            {
                BringToForeground();
                SwitchTopTab(TopTab.Multiplayer);
            },
            // The quick match's search, in the title bar while it runs (MainWindow.QuickMatch.cs).
            setQuickMatchPill: SetQuickMatchPill,
            libraryStop: LibraryStop);
        WireReturn();
        DiagnosticLog.Milestone("multiplayer tab attached");
        // New medals (design 121): the bell and their celebration (MainWindow.Achievements.cs).
        MultiplayerView.AchievementsUnlocked += OnAchievementsUnlocked;
        WireLibraryBoxes();
        InitSocialButton();
        MultiplayerView.TournamentTurnsChanged += RefreshMultiplayerTabCount;
        UpdateAccentResources(activeProfile);
        Controls.RankBadge.SetUserReducedEffects(_config.EffectsMode == "low");

        ApplyLanguage();
        DiagnosticLog.Milestone("labels and the mod's cover applied");  // ~100 ms: the cover and icon are decoded here

        // Apply the user's saved tab order to the nav bar and open the
        // first tab in that order (their "opens on launch" choice). Runs
        // here — after MultiplayerView.Attach() + ApplyLanguage() — so
        // that if the user put Multiplayer first, the view is already
        // wired to the session and its labels are localised before we
        // make it visible. Before the window shows, so there's no
        // visible flash of the default Library tab.
        ApplyTopTabOrder(switchToFirst: true);
        DiagnosticLog.Milestone("first tab chosen");

        RefreshModCards();
        ResetProgressUI();
        // Sync the right-content tab visibility with the saved _activeTab
        // restored by RestoreWindowState. SwitchContentTab needs Strings
        // (ApplyLanguage above) and the profile to be ready, so it can't
        // run from RestoreWindowState itself.
        SwitchContentTab(_activeTab);

        // Surface the tray icon if either MinimizeToTray or
        // ShowToastNotifications is on — the icon is the anchor point
        // for both flows. Recomputed every time Launcher Settings closes.
        UpdateTrayIconVisibility();

        // Offline mode: reflect the observed connectivity state (title-bar chip +
        // greying online-only controls). Subscribe to the app-wide signal and apply
        // the current state once now (online at startup until a call proves otherwise).
        // Detach on real close (Closed, not OnClosing — the latter has minimize-to-tray
        // / match-active early-returns that don't actually close the window).
        ConnectivityState.OfflineChanged += OnConnectivityChanged;
        Closed += (_, _) => ConnectivityState.OfflineChanged -= OnConnectivityChanged;
        ApplyOfflineModeUi(ConnectivityState.IsOffline);

        // Check for --update-now flag from elevated relaunch
        var args = Environment.GetCommandLineArgs();
        bool autoUpdate = Services.UpdateNowArg.IsPresent(args);
        var autoUpdateContext = InstallCompletionOf(Services.UpdateNowArg.ContextOf(args));
        if (autoUpdate)
            DiagnosticLog.Write($"Started with --update-now ({autoUpdateContext}): will auto-apply updates after check.");

        // Auto-check for updates on startup. Run all four checks IN PARALLEL
        // — launcher self-update (GitHub), mod patch check (aoe3wol.com),
        // translations index (GitHub) and mods catalog (GitHub) hit different
        // servers, so doing them concurrently roughly cuts the busy state to
        // the slowest one. Pre-fetching the translations index here means the
        // gear menu opens with the language list already populated — no
        // "Refresh" needed for the common case. Pre-fetching the catalog
        // means community mods appear in the top bar without a launcher
        // restart.
        // Auto-start-to-tray: when Windows launched us at login (the Run-key
        // registration appended --minimized, parsed into App.StartMinimized), hide
        // straight to the tray so the "run in background" experience doesn't pop a
        // window every login. The hide runs from App.ShowMainWindow AFTER Show() returns —
        // never from Loaded, which is inside Show() — and App parked the window OFF-SCREEN
        // (not minimized) so it composed at its real size first. Both orderings are
        // load-bearing and each one came from its own bug report; see
        // Services/TrayStartParking and MainWindow.HideToTrayAtStartup.
        // A manual double-click carries no --minimized arg, so it shows normally.
        // What put this window on screen, and at what size. Cheap, and it is the line that
        // was missing when a logon launch showed a black window: the log said the launcher
        // hid to the tray and then said nothing until the user clicked the tray icon ninety
        // seconds later, so there was no way to tell WHAT had shown it in between. The
        // native half is the line that was missing from the SECOND report: WPF said hidden
        // while the HWND was visible and maximized, and only a probe from outside could tell.
        IsVisibleChanged += (_, e) =>
        {
            DiagnosticLog.Write(
                $"MainWindow visible={e.NewValue} state={WindowState} "
                + $"at {Left:0}×{Top:0} sized {ActualWidth:0}x{ActualHeight:0} DIP; "
                + Services.TrayStartParking.DescribeNative(this) + ".");
            // The gap between "MainWindow constructed" and this is the largest unexplained block
            // of the startup, and it was only ever readable off whole-second timestamps.
            if (e.NewValue is true) DiagnosticLog.Milestone("window shown");
        };

        Loaded += (_, _) =>
        {
            DiagnosticLog.Milestone("window Loaded");
            LogDisplayScaling();
            // The tray-start hide is deliberately NOT here — it lives in
            // App.ShowMainWindow, after Show() returns. Loaded runs INSIDE Show(), and
            // hiding from in here is what left WPF and the HWND permanently out of step.
            // See MainWindow.HideToTrayAtStartup for the whole mechanism.
            // Running under someone else's Windows account comes FIRST, because it is what
            // explains where this launch's data is actually going — and because it makes the
            // other two notices wrong. A durable install would copy the launcher into the WRONG
            // account's %LocalAppData% and re-register auto-start in its hive, making the broken
            // thing sturdier; the seed balloon would announce an auto-start that cannot fire.
            // Skipping the install offer leaves its own marker unset, so it returns unchanged
            // once the account is sorted out.
            // Running under someone else's account makes the auto-start question wrong: the
            // Run key would land in the WRONG account's hive and could never fire. The
            // config stays unseeded, so the question comes back once that is sorted out.
            if (!MaybeWarnAboutAccountMismatch())
            {
                // ONE onboarding dialog per launch. The auto-start question goes first
                // because it is the one that changes what the machine does at logon, and
                // because the install offer below is gated on StartWithWindows — so a "no"
                // skips it by itself, and a "yes" leaves SelfInstallPromptShown unset and
                // the offer returns next launch.
                _ = MaybeAskAboutBackground() || MaybeOfferSelfInstall();
            }
            // Owed from a previous session: recording is enabled during a launch, where there is
            // no window to say so on, so the notice waits for the launcher to be on screen again.
            MaybeShowGameRecordingNotice();

            // --preview-toasts: sample cards, once the window and its ToastHost exist.
            // Last in the handler so nothing it does can disturb a real startup path.
            // It waits for the window to come to the front (15 s at most): routing sends every card
            // to the desktop while nobody is looking at the launcher, and a test launch often
            // starts behind another program, so the in-window cards would never be seen.
            if (App.PreviewToasts)
            {
                var shown = false;
                void Fire()
                {
                    if (shown) return;
                    shown = true;
                    PreviewNotificationToasts(App.PreviewToastsSet);
                }
                if (IsActive || Services.HarnessHandsOff.On) Fire();
                else
                {
                    EventHandler? onActive = null;
                    onActive = (_, _) => { Activated -= onActive; Fire(); };
                    Activated += onActive;
                    var fallback = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                    fallback.Tick += (_, _) => { fallback.Stop(); Activated -= onActive; Fire(); };
                    fallback.Start();
                }
            }

            // --open-settings: the settings window, for the same screenshot-script reason.
            if (App.OpenTab is { } openTab)
                SwitchTopTab(openTab.ToLowerInvariant() switch
                {
                    "workshop" => TopTab.Mods,
                    "multiplayer" => TopTab.Multiplayer,
                    _ => TopTab.Play,
                });
            if (App.OpenSettings)
            {
                LauncherSettingsButton_Click(this, new RoutedEventArgs());
                if (App.OpenSettingsSection is { } section) _launcherSettingsDialog?.ShowSectionNamed(section);
            }
            if (App.OpenModSettings)
            {
                DashboardSettingsButton_Click(this, new RoutedEventArgs());
                if (App.OpenModSettingsTab is { } modSection) _modPropertiesDialog?.ShowTabNamed(modSection);
            }

            // --preview-uninstall / --preview-antivirus: the two windows with made-up data.
            // Deferred so the main window finishes loading before a modal takes over.
            if (App.PreviewUninstall != null || App.PreviewAntivirus != null)
                Dispatcher.BeginInvoke(new Action(PreviewFileDialogs),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            if (App.PreviewDialog != null)
                Dispatcher.BeginInvoke(new Action(() => PreviewDialogState(App.PreviewDialog)),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            // --demo-tournaments: a populated bracket, painted by the real cards from
            // fabricated data. Needs the tab switch as well as the call, because the
            // launcher opens on whichever top tab the user's saved order puts first.
            if (App.DemoTournaments)
            {
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowDemoTournaments(App.DemoTournamentScenario);
            }

            if (App.DemoStats)
            {
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowDemoStats(App.DemoStatsScenario);
            }

            if (App.DemoRoom)
            {
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowDemoRoom(App.DemoRoomScenario);
            }

            if (App.DemoRooms)
            {
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowDemoRooms(App.DemoRoomsScenario);
            }

            // --demo-elo: one scene of the rating preview. Deferred like the file dialogs: some
            // scenes open a window of their own, and the bell's panel needs the main window in
            // front before it opens.
            if (App.DemoElo)
                Dispatcher.BeginInvoke(new Action(() => ShowEloDemo(App.DemoEloScenario)),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        };

        Loaded += async (_, _) =>
        {
            LauncherUpdateService.CleanupOldVersion();

            // Render the primary button from LOCAL install state before any network
            // work, mirroring the mod-switch path (ReloadActiveServiceAsync 1126+1137).
            // At cold start the button is otherwise Hidden until the (gated,
            // possibly-skipped) startup check runs — so offline, OR with
            // CheckUpdatesOnStartup off, PLAY would stay greyed for an already-installed
            // mod. _updateService resolved InstallPath synchronously in the ctor, so
            // this needs no await; the subsequent CheckAsync only refines it.
            _modIsInstalled = !string.IsNullOrEmpty(_updateService.InstallPath);
            UpdateGameUI();

            // CheckUpdatesOnStartup gates the four parallel network calls
            // that happen at boot. When the user has it off — typically
            // because they're on a metered connection or just want the
            // launcher to be silent — we skip the entire WhenAll. The
            // launcher still works fully from cached state (catalog
            // cache, last-known mod version, etc., all populated by my
            // earlier phases). The --update-now command-line flag below
            // is honoured regardless: it's an explicit user/elevated-
            // relaunch request, not a passive auto-check.
            if (_config.CheckUpdatesOnStartup)
            {
                // News is NOT in here. It paints a panel and nothing else, so a launch that
                // went straight to the tray was fetching it for a window nobody was looking
                // at; it now waits for the window to actually appear. The other four stay
                // unconditional on purpose — an update the launcher did not look for is an
                // update the player does not get, and the catalogue and translations decide
                // which mod the update check is even ABOUT.
                // (The catalog-refresh throttle is seeded at its field declaration — Activated
                // fires before Loaded, so seeding it anywhere in here is too late.)
                await Task.WhenAll(
                    CheckForLauncherUpdateAsync(),
                    CheckAsync(),
                    RefreshTranslationIndexAsync(),
                    RefreshCatalogAsync());
                DiagnosticLog.Milestone("startup checks finished");

                // Cold-cache backstop for the saved active mod: with no catalog cache
                // on disk (fresh install, cache cleared) the constructor's prime found
                // nothing, so a saved community mod fell back to WoL. The catalog has
                // now loaded — if the saved id resolves, switch to it. No-op in the
                // common case (the prime already got it, so the ids match) and
                // LoadModProfile early-returns on a same-id call.
                DiagnosticLog.Time("ReconcileSavedActiveMod", ReconcileSavedActiveMod);

                // The catalog fetch may have surfaced new community mods
                // that weren't visible during the initial RefreshModCards()
                // call in the constructor. Re-render so they show up.
                // Cheap no-op for the common case where the catalog
                // returned the same set (RefreshModCards just rebuilds
                // the panel from ModRegistry.All which is idempotent).
                QueueModCardsRefresh();

                // Fire-and-forget: sweep the OTHER installed mods for update /
                // new-translation notifications once at startup (the active mod
                // is already covered by CheckAsync / RefreshTranslationIndexAsync
                // above). Background so it never delays first paint.
                _ = SweepInstalledModsForNotificationsAsync();
            }
            else
            {
                DiagnosticLog.Write(
                    "Startup auto-check disabled (CheckUpdatesOnStartup=false); using cached state.");
                // News still loads from cache when auto-check is off — but through
                // EnsureForegroundWorkStarted like every other visible-only fetch, so a
                // hidden launch does not do it either.
            }

            if (!App.StartMinimized)
                DiagnosticLog.Time("EnsureForegroundWorkStarted", EnsureForegroundWorkStarted);
            // Armed either way: a launcher started minimised at logon is precisely the one
            // that needs to keep telling the user about patches.
            else EnsureBackgroundPollStarted();

            // One-time-per-launch migration sweep for the "disk cache only for
            // installed + active" policy: older builds cached images for every
            // Workshop card ever rendered. Runs AFTER the catalog refresh above
            // (so community ids are known) and is the policy's single opt-out
            // point — remove this call to keep pre-existing cached assets.
            _ = PurgeNonEligibleModAssetsAsync();

            if (_modIsInstalled)
            {
                _ = Task.Run(InstallerService.TryCleanupTemp);
                _ = Task.Run(NativeInstallService.TryCleanupTemp);

                // Startup parity hook. RemoveStaleBuildArtifacts is now a
                // no-op (the launcher keeps the payload byte-faithful and
                // strips nothing); the call is kept as the single home for
                // the "strip nothing" policy. It used to strip "stale"
                // files here, but every one of them is also present in a
                // canonical original-installer install, so stripping them
                // diverged us from peers — the same lesson as the .xml.xmb bug.
                var activeProfile = _updateService.Profile;
                var activeInstall = _updateService.InstallPath;
                if (!string.IsNullOrEmpty(activeInstall))
                {
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            NativeInstallService.RemoveStaleBuildArtifacts(activeProfile, activeInstall);
                        }
                        catch (Exception ex)
                        {
                            DiagnosticLog.Write($"Startup RemoveStaleBuildArtifacts: {ex.Message}");
                        }
                    });
                }
            }
            // --update-now (elevated relaunch) must apply the pending update even when
            // the user turned startup checks off — otherwise CheckAsync never ran, so
            // _pendingDownloads is empty and the elevated apply silently no-ops. Run a
            // one-off check here so the pending list is populated (matches the intent
            // of the "honoured regardless" comment on the CheckUpdatesOnStartup gate).
            if (autoUpdate && _modIsInstalled && !_config.CheckUpdatesOnStartup)
                await CheckAsync();

            if (autoUpdate && _modIsInstalled && _pendingDownloads.Count > 0)
            {
                // The context survives the elevation, so the bell says "installed" after what the
                // player experienced as an installation.
                await ApplyAsync(autoUpdateContext);
            }

            // An elevated relaunch that exists to finish a repair the unelevated launcher stopped at
            // the admin prompt (RepairResume). Not combined with --update-now: each carries one job.
            var repairTicket = Services.Repair.RepairResume.TryParse(args);
            if (repairTicket != null && !autoUpdate)
                await ResumeRepairAfterElevationAsync(repairTicket, InstallCompletionOf(Services.Repair.RepairResume.ContextOf(args)));

            // ---- We are the binary a startup auto-update just restarted into ----
            // A launcher that closed and reopened by itself reads as a crash unless something
            // says otherwise, and this one did it before the user had touched anything. One
            // card, no bell entry: the announcements feed already covers every release, so a
            // history row here would be the same news twice.
            // Harness only: --open-profile=<user id> opens that player's profile once signed in, so
            // the testbed can show another player's page without a cursor (the links are text).
            if (Services.HarnessMode.Active
                && args.FirstOrDefault(a => a.StartsWith("--open-profile=", StringComparison.OrdinalIgnoreCase)) is { } openProfileArg)
            {
                var who = openProfileArg["--open-profile=".Length..];
                for (int i = 0; i < 40 && !MultiplayerView.IsSignedIn; i++) await Task.Delay(250);
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.OpenProfileOf(who, who);
            }

            if (WarsOfLibertyLauncher.App.FromUpdate)
            {
                DiagnosticLog.Write(
                    $"Started from a self-update; now on {LauncherUpdateService.CurrentInformationalTag}.");
                ShowAppToast(new Controls.AppToast.ToastOptions(
                    Tone: Controls.AppToast.ToastTone.Ok,
                    Icon: Controls.AppToast.ToastIcon.Check,
                    Title: Strings.Get("StartupUpdateDoneTitle"),
                    Body: Strings.Format(
                        "StartupUpdateDoneBody", LauncherUpdateService.CurrentInformationalTag),
                    Actions: Array.Empty<Controls.AppToast.ToastAction>()));
            }

            MaybeWarnInterruptedOperation();

            // ---- Discord "Join" deep links (wol-launcher://join/<id>) ----
            // A later launch forwards its link over the single-instance pipe and
            // App raises JoinRequested on the UI thread; a cold-start link (this
            // very launch was the click) is stashed in App.PendingJoinLobbyId.
            WarsOfLibertyLauncher.App.JoinRequested += id => _ = HandleJoinDeepLink(id);
            if (WarsOfLibertyLauncher.App.PendingJoinLobbyId is { } coldStartJoin)
            {
                WarsOfLibertyLauncher.App.ClearPendingJoin();
                _ = HandleJoinDeepLink(coldStartJoin);
            }

            // ---- "Follow this translator" links (wol-launcher://add-source?…) ----
            // Same two routes as the join link. Shown once the window has settled, so the
            // confirmation doesn't open behind a startup dialog.
            WarsOfLibertyLauncher.App.AddSourceRequested += src => _ = HandleAddSourceDeepLinkAsync(src);
            if (WarsOfLibertyLauncher.App.PendingAddSource is { } coldStartSource)
            {
                WarsOfLibertyLauncher.App.ClearPendingAddSource();
                _ = Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,
                    new Action(() => _ = HandleAddSourceDeepLinkAsync(coldStartSource)));
            }
        };

        // Live refresh — bring catalog edits in without a restart (user-chosen
        // "Ambos": periodic + on-focus + manual button).
        //
        // BOTH automatic triggers honour CheckUpdatesOnStartup: a user who turned
        // background checks off (metered connection / wants the launcher silent)
        // must NOT get continuous GitHub traffic. The manual "Actualizar" button
        // stays unconditional — an explicit action is always allowed.
        //
        // On focus: the user typically alt-tabs back to the launcher right after
        // editing the repo, so this is the most natural trigger. Throttled to
        // 60s so rapid focus changes (incl. closing a child dialog) don't spam
        // the network; a forced catalog re-fetch piggybacks only when ≥5 min
        // since the last one (API budget).
        Activated += async (_, _) =>
        {
            if (!_config.CheckUpdatesOnStartup) return;
            if ((DateTime.UtcNow - _lastFocusRevalidateUtc) < TimeSpan.FromSeconds(60))
                return;
            _lastFocusRevalidateUtc = DateTime.UtcNow;
            await MaybeForceCatalogRefreshAsync();
            await RevalidateVisibleAssetsAsync(activeOnly: false);
        };

        // Background "new room created" notifier. Created unconditionally so the
        // Settings toggle can enable it at runtime; the tick self-gates on the
        // feature toggle + metered mode + sign-in. 90 s ⇒ ~960 /lobbies calls/day,
        // well under the backend's 2000/day per-IP cap.
        _lobbyNotifyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(90) };
        _lobbyNotifyTimer.Tick += async (_, _) => await PollNewRoomsAsync();
        _lobbyNotifyTimer.Start();
    }

    /// <summary>
    /// Background poll of the lobby list to surface a Windows notification when
    /// ANY user creates a new room (for a mod the user has installed). Detection
    /// lives ONLY here (not in the MP tab's render poll). Non-fatal.
    /// </summary>
    private async Task PollNewRoomsAsync()
    {
        // Respect the feature toggle and the "metered / stay silent" setting; only
        // notify signed-in MP users (the audience who could actually join).
        if (!_config.NotifyNewRooms || !_config.CheckUpdatesOnStartup) return;
        if (_multiplayerSession.Status != Services.Multiplayer.MultiplayerSession.SessionStatus.SignedIn)
            return;
        // The fallback for the live channel: while it announces rooms itself, asking every 90 s is a
        // request for rooms already announced. Back on as soon as the channel drops.
        if (!Services.Multiplayer.RoomsPageRefresh.ShouldPollForNewRooms(MultiplayerView?.LiveRoomPushActive == true))
            return;

        try
        {
            var list = await _multiplayerSession.Api.ListLobbiesAsync();
            var lobbies = list?.Lobbies;
            if (lobbies == null) return;

            // First successful poll: seed the baseline silently so existing rooms
            // don't bell — only rooms created AFTER this fire a notification.
            if (!_lobbyBaselineSeeded)
            {
                foreach (var l in lobbies)
                    if (!string.IsNullOrEmpty(l.Id)) _knownLobbyIds.Add(l.Id);
                _lobbyBaselineSeeded = true;
                return;
            }

            var me = _multiplayerSession.CurrentUser;
            foreach (var l in lobbies)
            {
                if (string.IsNullOrEmpty(l.Id) || _knownLobbyIds.Contains(l.Id)) continue;
                _knownLobbyIds.Add(l.Id);

                // Skip my own room, and rooms for a mod I don't have (can't join).
                bool isMine = me != null && (
                    (!string.IsNullOrEmpty(l.Host?.Id) && string.Equals(l.Host.Id, me.Id, StringComparison.Ordinal))
                    || (!string.IsNullOrEmpty(l.Host?.DiscordUsername)
                        && string.Equals(l.Host.DiscordUsername, me.DiscordUsername, StringComparison.OrdinalIgnoreCase)));
                if (isMine) continue;
                if (!IsModInstalled(l.ModId)) continue;
                // Same rule as the pushed card (OnNewRoomFromWs): a quick match searching in this
                // mod already weighs the room, and a card inviting a hand-join would undo it.
                if (MultiplayerView?.IsQuickMatchSearchingMod(l.ModId) == true)
                {
                    _notifications.TryMarkRoomNotified(l.Id);
                    continue;
                }

                var hostName = l.Host?.DisplayName;
                if (string.IsNullOrWhiteSpace(hostName) || hostName == "-") hostName = l.Host?.DiscordUsername;
                if (string.IsNullOrWhiteSpace(hostName) || hostName == "-") hostName = "—";
                var title = string.IsNullOrWhiteSpace(l.Title) ? "—" : l.Title;

                // Room notifications no longer land in the bell — surface a Windows
                // toast plus a dot on the MULTIPLAYER tab / Rooms subtab instead.
                if (_notifications.TryMarkRoomNotified(l.Id))
                {
                    ShowToast(
                        Strings.Get("MpNotifRoomCreatedTitle"),
                        Strings.Format("MpNotifRoomCreatedBody", title, hostName));
                    if (_activeTopTab != TopTab.Multiplayer) SetMultiplayerTabDot(true);
                    MultiplayerView?.SetNewRoomIndicator(true);
                    Services.SoundService.PlayConnect(ambient: true);
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"PollNewRooms failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Real-time "new room" push from <c>/global/ws</c> (via <see cref="MultiplayerView"/>).
    /// Shares the poll's dedup so a room is announced once: it feeds
    /// <see cref="_knownLobbyIds"/> (so the 90 s poll skips it) and gates on
    /// <see cref="NotificationCenter.TryMarkRoomNotified"/> (persistent). Skips my own
    /// room + mods I don't have, then shows the in-app toast (with a Join action) and
    /// sets the same tab/subtab dots the poll uses. Runs on the UI thread.
    /// </summary>
    /// <summary>
    /// The backend decided a match that had gone down without a result — from a recording one of
    /// its players read after the report was already in.
    ///
    /// <para>The room closed minutes ago, so there is no card and no lobby window left to
    /// update: without this bell the correction would only ever be found by someone who happened
    /// to open their History. Deduped on the match id inside
    /// <see cref="NotificationCenter.RaiseMatchRated"/>, because the global socket can deliver
    /// the same frame twice and again after a restart.</para>
    /// </summary>
    /// <summary>
    /// A refund in the player's standing (design 55n), raised once in the bell. "Points refunded ·
    /// 1v1" and the same sentence the profile banner shows; the banned opponent is never named,
    /// because nothing in the refund could name him.
    /// </summary>
    private void OnRatingRefund(Models.Multiplayer.RefundNotice refund)
    {
        try
        {
            var mode = NoticeText.Of(refund.IsTeam ? "MpModeTeams" : "MpModeOneVsOne");
            _notifications?.RaiseRatingRefund(
                refund.RefundId,
                NoticeText.InOneLine(NoticeText.Of("NotifRefundTitle"), mode),
                Services.Multiplayer.RefundView.Notice(refund.Points));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"OnRatingRefund failed: {ex.Message}");
        }
    }

    private void OnMatchRatedFromWs(Models.Multiplayer.MatchRatedNotice notice)
    {
        try
        {
            // Win / loss / neither, on the same thresholds the card and the profile tally use,
            // so the three can never disagree about the same row.
            var verdict = notice.Result == null
                ? null
                : notice.Result >= 0.999 ? NoticeText.Of("MpResultWin")
                : notice.Result <= 0.001 ? NoticeText.Of("MpResultLoss")
                : null;

            var delta = Services.Multiplayer.MatchOutcomeView.Delta(
                notice.RatingBefore, notice.RatingAfter);

            // A match that STOPPED counting is a different piece of news from a result: the
            // loser's game crashed, verified, and the server voided it. Painting the verdict
            // here would tell somebody they lost rating on a match that moved nothing.
            //
            // Same for a result that arrived after its rating season had ended: the server kept
            // the result and moved nobody's rating, because an ended season's table is final.
            var body = notice.UnratedReason == "game_crashed"
                ? NoticeText.Of("NotifMatchVoidedCrashBody")
                : notice.UnratedReason == "season_closed"
                ? NoticeText.Of("NotifMatchSeasonClosedBody")
                : verdict == null
                    ? NoticeText.Of("NotifMatchRatedBodyPlain")
                    : delta == null
                        ? NoticeText.Of("NotifMatchRatedBody", verdict)
                        : NoticeText.Of("NotifMatchRatedBodyDelta", verdict, delta);

            _notifications?.RaiseMatchRated(
                notice.ModId, notice.MatchId, NoticeText.Of("NotifMatchRatedTitle"), body);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"OnMatchRatedFromWs failed: {ex.Message}");
        }
    }

    private void OnNewRoomFromWs(string lobbyId, string title, string modId, string hostUserId, string hostLogin)
    {
        try
        {
            if (string.IsNullOrEmpty(lobbyId)) return;
            _knownLobbyIds.Add(lobbyId);   // keep the fallback poll from re-announcing it

            // The same switch the 90-s poll obeys: with room notifications off, a pushed room
            // raised the card, the dots and the sound anyway. Not gated on "check for updates":
            // that one is about network traffic, and the push costs none.
            // A friend's room has a switch of its own (Settings → Friends), so it is announced with
            // the other rooms off, and says whose it is.
            var friendRoom = _config.NotifyFriendRooms && MultiplayerView?.IsFriend(hostUserId) == true;
            if (!_config.NotifyNewRooms && !friendRoom)
            {
                DiagnosticLog.Write($"New room {lobbyId}: skipped — room notifications are off.");
                return;
            }

            // Every early return LOGS. This path used to be completely silent, so "the
            // room notification didn't appear" was indistinguishable between a bug and
            // any of these three deliberate filters — and the answer is usually one of
            // them (hosting the room yourself is the common one).
            var me = _multiplayerSession.CurrentUser;
            if (me != null && !string.IsNullOrEmpty(hostUserId)
                && string.Equals(hostUserId, me.Id, StringComparison.Ordinal))
            {
                DiagnosticLog.Write($"New room {lobbyId}: skipped — it's my own room.");
                return;
            }
            if (!IsModInstalled(modId))
            {
                DiagnosticLog.Write($"New room {lobbyId}: skipped — mod '{modId}' not installed.");
                return;
            }
            // A quick match is searching in this mod: it already weighs every room of it, and
            // joining a NEWER one by hand from this card would undo the rule that makes two
            // searchers meet (the newer moves to the older). Marked as announced so the poll
            // does not raise it later either.
            if (MultiplayerView?.IsQuickMatchSearchingMod(modId) == true)
            {
                _notifications.TryMarkRoomNotified(lobbyId);
                DiagnosticLog.Write($"New room {lobbyId}: skipped — a quick match is searching in '{modId}'.");
                return;
            }

            // Persistent dedup shared with the poll — first-seen only.
            if (!_notifications.TryMarkRoomNotified(lobbyId))
            {
                DiagnosticLog.Write($"New room {lobbyId}: skipped — already announced.");
                return;
            }

            var host = string.IsNullOrWhiteSpace(hostLogin) ? "—" : hostLogin;
            var name = string.IsNullOrWhiteSpace(title) ? "—" : title;
            var modName = ModRegistry.Find(modId)?.DisplayName ?? modId;

            ShowAppToast(new Controls.AppToast.ToastOptions(
                Controls.AppToast.ToastTone.Ok, Controls.AppToast.ToastIcon.Plus,
                Strings.Format("MpToastNewRoomTitle", host),
                $"{name} · {modName}",
                new[]
                {
                    new Controls.AppToast.ToastAction(Strings.Get("MpToastJoin"), Controls.AppToast.ToastButton.Join, () =>
                    {
                        // The click can come from the DESKTOP card, with the launcher
                        // minimised or hidden in the tray — switching tabs on a window
                        // nobody can see would look like the button did nothing.
                        // No-op when it is already up front.
                        BringToForeground();
                        SwitchTopTab(TopTab.Multiplayer);
                        _ = MultiplayerView?.JoinByLobbyIdAsync(lobbyId);
                    }),
                },
                ModId: modId,
                Person: MultiplayerView?.ToastPersonOf(hostUserId, host, markFriend: true)));

            if (_activeTopTab != TopTab.Multiplayer) SetMultiplayerTabDot(true);
            MultiplayerView?.SetNewRoomIndicator(true);
            // Ambient: "Do not disturb" silences it with the card; the dots stay.
            Services.SoundService.PlayConnect(ambient: true);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"OnNewRoomFromWs failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Is the given mod id installed on this PC? Ported from
    /// <c>MultiplayerTab.IsModInstalledLocally</c> so the background room-notifier
    /// only notifies about rooms the user could actually join.
    /// </summary>
    private bool IsModInstalled(string modId)
    {
        try
        {
            if (string.IsNullOrEmpty(modId)) return false;
            var state = _config.GetState(modId);
            if (!string.IsNullOrEmpty(state.InstallPath)) return true;
            var profile = ModRegistry.Find(modId);
            if (profile is { IsStockGame: true })
                return !string.IsNullOrEmpty(GameLauncher.FindAoe3InstallRoot(_config));
            return false;
        }
        catch { return false; }
    }

    /// <summary>What the central feed says about the catalog, or that it says nothing.</summary>
    private readonly CatalogSignal _catalogSignal = new();

    /// <summary>
    /// Forces a catalog manifest re-fetch (skipping the 24h TTL) when the central feed says the
    /// catalog changed (<see cref="CatalogSignal"/>). With no feed to ask, IF at least
    /// 5 minutes have passed since the last forced fetch — a single shared
    /// throttle so the focus handler and the periodic timer can't double up and
    /// blow the GitHub API budget (60/h per IP). Re-renders the cards on change.
    /// </summary>
    private bool _catalogRefreshInFlight;
    private async Task MaybeForceCatalogRefreshAsync()
    {
        // The throttle check and its set straddle an await, so a timer tick and
        // a focus event could both pass it and fire two FetchAsync calls. The
        // in-flight flag (set before any await) makes it single-shot.
        if (_catalogRefreshInFlight) return;
        var now = DateTime.UtcNow;
        // Offline it is asked for as before: any answer is what tells that the network is back.
        if (_catalogSignal.Knows(now) && !ConnectivityState.IsOffline)
        {
            if (!_catalogSignal.ShouldRead(_config.CatalogCommit, ModRegistry.LastFetch, now)) return;
            DiagnosticLog.Write("Catalog: the notification server names a commit not held yet - reading it from GitHub.");
        }
        else if ((now - _lastCatalogRefreshUtc) < TimeSpan.FromMinutes(5))
            return;
        _catalogRefreshInFlight = true;
        try
        {
            await RefreshCatalogAsync(force: true);   // updates _lastCatalogRefreshUtc
            RefreshModCards();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MaybeForceCatalogRefresh: {ex.Message}");
        }
        finally
        {
            _catalogRefreshInFlight = false;
        }
    }

    /// <summary>
    /// Re-runs the lazy asset fetch/revalidation so a catalog image change
    /// (replaced 200 / deleted 404) is reflected without a restart. Clears the
    /// per-session fetch guards and re-invokes <see cref="EnsureModAssetsAsync"/>
    /// (its Phase-2 conditional GETs do the detection + repaint). Calling
    /// RefreshModCards alone wouldn't work — its kick runs one real pass per mod
    /// per session, behind exactly these guards. <paramref name="activeOnly"/> limits the
    /// periodic timer to the dashboard mod (fewer background GETs); focus/button
    /// pass false to cover the Workshop grid too. Reentrancy-guarded.
    /// </summary>
    private async Task RevalidateVisibleAssetsAsync(bool activeOnly)
    {
        if (_revalidateInFlight) return;
        _revalidateInFlight = true;
        try
        {
            _assetFetchAttempted.Clear();
            _screenshotFetchAttempted.Clear();
            if (activeOnly)
            {
                await EnsureModAssetsAsync(_updateService.Profile);
            }
            else
            {
                foreach (var p in ModRegistry.All)
                    await EnsureModAssetsAsync(p);
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"RevalidateVisibleAssets: {ex.Message}");
        }
        finally
        {
            _revalidateInFlight = false;
        }
    }

    /// <summary>
    /// Brings every surface that lists the mods up to date with <see cref="ModRegistry.All"/> and
    /// the active profile: kicks each mod's asset fetch and repaints the Workshop.
    ///
    /// <para><b>It used to build a row of cards first, for a strip nobody could see</b> —
    /// <c>ModCardsPanel</c> lives inside <c>LegacyPlayContent</c>, which is Collapsed for good. Each
    /// card probed the disk twice and decoded an icon, and this runs three or four times while the
    /// launcher starts (the constructor, the catalog merge, every icon that resolves): measured at
    /// 0.6-1 s a time on a fast PC, all of it on the UI thread before the window could answer. The
    /// one thing those cards did that IS needed is kept — the asset kick, which
    /// <see cref="EnsureModAssetsAsync"/> gates itself and runs once per mod per session.</para>
    /// </summary>
    private void RefreshModCards()
    {
        foreach (var profile in ModRegistry.All)
            _ = EnsureModAssetsAsync(profile);
        RefreshModsBrowser();
    }

    /// <summary>Whether the Workshop has missed a repaint while it was not on screen.</summary>
    private bool _modsBrowserStale;
    private bool _modsBrowserHooked;

    /// <summary>
    /// Re-renders the Workshop's mod list from <see cref="ModRegistry.All"/> — but only while it is
    /// on screen. Hidden, it is marked stale and painted the moment it shows: during start it used
    /// to be rebuilt four or five times off-screen, once per catalog merge and icon, for a tab the
    /// player usually never opens in that session.
    /// </summary>
    private void RefreshModsBrowser()
    {
        ScheduleLibraryRefresh();
        if (!_modsBrowserHooked)
        {
            _modsBrowserHooked = true;
            // IsVisible, not Visibility: hiding the whole window to the tray also hides the
            // Workshop, and coming back from the tray onto it must repaint what changed meanwhile.
            ModsBrowserView.IsVisibleChanged += (_, _) =>
            {
                if (ModsBrowserView.IsVisible && _modsBrowserStale) RefreshModsBrowser();
            };
        }
        if (!ModsBrowserView.IsVisible)
        {
            _modsBrowserStale = true;
            return;
        }
        _modsBrowserStale = false;
        DiagnosticLog.Time("  workshop browser", () => ModsBrowserView.Populate(
            ModRegistry.All,
            _updateService.Profile.Id,
            _config.Language,
            BuildModRowState));
    }

    /// <summary>
    /// Per-profile structured state for the catalog view. Reads from the
    /// CheckResult cache when available (so revisits paint installed +
    /// versioned without disk I/O); falls back to the per-mod state +
    /// on-disk install probe (<see cref="IsProfileInstalledLocally"/>) otherwise.
    /// </summary>
    private Controls.ModRowState BuildModRowState(ModProfile profile)
    {
        bool isActive = string.Equals(
            profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase);

        string current = "";
        string available = "";
        bool installed;
        bool hasUpdate = false;

        if (_checkResultCache.TryGetValue(profile.Id, out var cached))
        {
            current = cached.CurrentVersion?.Ver ?? "";
            available = cached.LatestVersion?.Ver ?? "";
            installed = cached.IsValidInstall;
            // One judge for every mechanism. PendingDownloads is a WolPatcher concept and is
            // empty by construction for GitHubReleases / Manual / DelegatedExternal, so
            // reading it here left the badge and the "Updates" filter blind to those mods.
            hasUpdate = Services.UpdateVerdict.HasUpdate(
                cached, profile, _config.GetState(profile.Id));
        }
        else
        {
            installed = IsProfileInstalledLocally(profile);
            var state = _config.GetState(profile.Id);
            current = state.LastKnownVersion;
            // What the last session's check learned, until this session's answers.
            hasUpdate = installed && Services.UpdateVerdict.HasUpdateFromLastKnown(profile, state);
        }

        Controls.ModRowStatus status = installed
            ? (hasUpdate ? Controls.ModRowStatus.UpdateAvailable : Controls.ModRowStatus.Installed)
            : Controls.ModRowStatus.NotInstalled;

        return new Controls.ModRowState
        {
            Status = status,
            CurrentVersion = current,
            AvailableVersion = available,
            IsActive = isActive,
            // Workshop redesign: per-row Add/Remove toggle is driven
            // by the user's personal collection. Built-ins are always
            // implicitly "in collection" and rendered as a disabled
            // "Built-in" pill (handled by ModsBrowser.BuildRowAction).
            IsInUserCollection = _config.IsUserMod(profile.Id),
            IsBuiltIn = ModRegistry.IsBuiltIn(profile.Id),
        };
    }

    /// <summary>
    /// Is this mod installed on THIS machine? The single install-detection
    /// rule shared by <see cref="BuildModRowState"/> (row badges) and the
    /// disk-cache gate (<see cref="ShouldCacheAssetsToDisk"/>): the cached
    /// CheckResult when one exists, else the saved per-mod path validated by
    /// content (<see cref="SavedPathLooksValid"/>), else the disk probe.
    /// </summary>
    private bool IsProfileInstalledLocally(ModProfile profile)
    {
        if (_checkResultCache.TryGetValue(profile.Id, out var cached))
            return cached.IsValidInstall;

        bool isActive = string.Equals(
            profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase);
        var state = _config.GetState(profile.Id);
        string? path = isActive ? _updateService.InstallPath : state.InstallPath;

        // Remembered for a minute, keyed by the path it was asked about. The Library is redrawn
        // several times while the launcher starts and each redraw asked the disk again for every
        // mod; for an overlay mod with no saved path that is a search for AoE3 across every drive,
        // the registry and Steam, which keeps its own answer only 3 s. Installing, updating or
        // uninstalling a mod forgets its entry (ForgetCheckResult).
        long now = DateTime.UtcNow.Ticks;
        if (_installedMemo.TryGetValue(profile.Id, out var memo)
            && string.Equals(memo.Path, path, StringComparison.OrdinalIgnoreCase)
            && now - memo.At < InstalledMemoTicks)
            return memo.Installed;

        bool installed = InstalledOnDisk(profile, path);
        _installedMemo[profile.Id] = (path, installed, now);
        return installed;
    }

    private readonly Dictionary<string, (string? Path, bool Installed, long At)> _installedMemo =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly long InstalledMemoTicks = TimeSpan.FromSeconds(60).Ticks;

    /// <summary>
    /// The disk half of <see cref="IsProfileInstalledLocally"/>: the saved path validated by
    /// content, else the probe. Touches no UI state, so it may run on a worker.
    /// </summary>
    private static bool InstalledOnDisk(ModProfile profile, string? savedPath)
    {
        if (!string.IsNullOrEmpty(savedPath)
            && Directory.Exists(savedPath)
            && SavedPathLooksValid(savedPath, profile))
            return true;

        return !string.IsNullOrEmpty(ResolveProbedInstallPath(profile));
    }

    /// <summary>
    /// Disk-cache policy gate: only mods the user actually has — installed,
    /// the active dashboard mod (its dashboard must work offline and its
    /// shortcut icon needs a real file), or the mod with the operation in
    /// flight (so a fresh install has its icon on disk before
    /// <c>CreateShortcuts</c> runs) — get their images written to
    /// <c>mod-assets\</c>. Everything else paints live from the catalog URL
    /// so browsing the Workshop can't fill the disk.
    /// </summary>
    private bool ShouldCacheAssetsToDisk(ModProfile profile)
        => IsProfileInstalledLocally(profile)
           || string.Equals(profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase)
           || string.Equals(profile.Id, _operatingModId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A round disc showing a mod's icon, falling back to an accent-coloured monogram
    /// when it has none.
    ///
    /// <para>Extracted so the Workshop cards and the CAMBIAR JUEGO switcher share one
    /// implementation — the monogram fallback and the asset kick are easy to get subtly
    /// different in a second copy, and then two surfaces disagree about the same mod.</para>
    ///
    /// <para>The <c>EnsureModAssetsAsync</c> kick is UNCONDITIONAL by design: with live
    /// URL painting the brush is rarely null, so a "only when unloaded" gate would never
    /// fire for a newly-installed mod. That method gates internally on
    /// installed/active/operating and keeps one real pass per mod per session.</para>
    /// </summary>
    private System.Windows.Controls.Border BuildModIconDisc(
        ModProfile profile, double size, System.Windows.Media.Brush fallbackBg)
    {
        var iconBrush = TryLoadTileImage(profile.ResolveIconSource());
        _ = EnsureModAssetsAsync(profile);

        UIElement iconChild;
        System.Windows.Media.Brush iconBg;
        if (iconBrush != null)
        {
            iconChild = new System.Windows.Controls.Border();
            iconBg = iconBrush;
        }
        else
        {
            iconChild = new System.Windows.Controls.TextBlock
            {
                Text = string.IsNullOrEmpty(profile.DisplayName)
                    ? "?"
                    : profile.DisplayName[..1].ToUpperInvariant(),
                FontSize = size * 0.47,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            iconBg = fallbackBg;
        }

        return new System.Windows.Controls.Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = iconBg,
            Child = iconChild,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>
    /// Tile-side equivalent of <see cref="Services.UpdateService"/>'s install
    /// detection: rejects a cached install path that satisfies
    /// <see cref="Directory.Exists(string)"/> but isn't a real install of this
    /// mod. Detection is by CONTENT (probe file + optional marker), never by
    /// folder name — see <see cref="Services.ModInstallProbe"/> for the rule.
    /// The marker is what tells a real WoL folder apart from vanilla AoE3,
    /// which also carries the probe file.
    /// </summary>
    private static bool SavedPathLooksValid(string saved, ModProfile profile)
        => ModInstallProbe.LooksLikeModInstall(saved, profile);

    /// <summary>
    /// Best-effort path resolution: for in-place mods we look inside every
    /// detected AoE3 install for the profile's <c>InstallProbeFile</c>; for
    /// isolated-folder mods we fall back to the profile's
    /// <c>DefaultInstallFolder</c>. Returns null if the probe fails.
    /// </summary>
    private static string? ResolveProbedInstallPath(ModProfile profile)
    {
        if (string.IsNullOrEmpty(profile.InstallProbeFile)) return null;

        if (profile.InstallType == ModInstallType.InPlaceOverlay)
        {
            foreach (var aoe3 in AoE3Detector.FindAll())
            {
                foreach (var root in new[] { aoe3.GameFolder, aoe3.ModRoot })
                {
                    if (string.IsNullOrEmpty(root)) continue;
                    var probe = Path.Combine(root, profile.InstallProbeFile);
                    if (File.Exists(probe)) return root;
                }
            }
            return null;
        }

        if (!string.IsNullOrEmpty(profile.DefaultInstallFolder))
        {
            var probe = Path.Combine(profile.DefaultInstallFolder, profile.InstallProbeFile);
            if (File.Exists(probe)) return profile.DefaultInstallFolder;
        }
        return null;
    }

    /// <summary>
    /// Backstop for "the launcher opened on the wrong mod because the saved id
    /// couldn't be resolved yet". The constructor picks the active profile from
    /// <see cref="ModRegistry.All"/>, which only knows community mods once the
    /// catalog has been primed from cache or refreshed online; with NO cache on
    /// disk the prime finds nothing and a saved community mod silently degrades
    /// to WoL. Called right after the startup catalog refresh: if the saved id now
    /// resolves and isn't what we're showing, switch to it.
    ///
    /// Deliberately routes through <see cref="LoadModProfile"/> (the same path the
    /// MODS switcher uses) rather than re-implementing the swap, and is a no-op in
    /// the common case where the cache prime already resolved the mod.
    /// </summary>
    private void ReconcileSavedActiveMod()
    {
        try
        {
            var savedId = _config.ActiveModId;
            if (string.IsNullOrEmpty(savedId)) return;
            if (string.Equals(_updateService.Profile.Id, savedId, StringComparison.OrdinalIgnoreCase))
                return;

            var target = ModRegistry.Find(savedId);
            if (target == null) return;   // still unknown (catalog offline) — keep what we show

            DiagnosticLog.Write(
                $"Saved active mod '{savedId}' resolved after the catalog refresh — " +
                $"switching from '{_updateService.Profile.Id}'.");
            LoadModProfile(target);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ReconcileSavedActiveMod failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Switches the launcher to the given mod profile in place, without
    /// restarting the process. Pre-flights against busy state (download in
    /// progress, game running) and surfaces a friendly message instead of
    /// silently dropping the request.
    /// </summary>
    private async void LoadModProfile(ModProfile target)
    {
        if (string.Equals(_updateService.Profile.Id, target.Id, StringComparison.OrdinalIgnoreCase))
            return;
        var clickedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        var fromId = _updateService.Profile.Id;

        // Pre-flight: only real operations (install / update / uninstall /
        // verify) block a mod switch. The read-only CheckAsync that refreshes
        // version + pending-downloads info also flips _isBusy=true, but it's
        // safe to switch over — we cancel that previous check below and the
        // new switch starts its own. Without this distinction, clicking mods
        // faster than the background check completes fired the "operation in
        // progress" popup even though nothing the user cared about was
        // actually running.
        // A LONG op (install / update) runs in the BACKGROUND: allow switching to another
        // installed mod (and playing it) while it continues. Only the shorter ops that
        // re-read _updateService (repair / verify / uninstall) still block a switch.
        if (_isBusy && !_isCheckOnly && !_operationIsBackgroundable)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgModSwitchBlockedTitle"),
                Strings.Get("DlgModSwitchBusyBody"),
                ConfirmTone.Info);
            return;
        }
        if (_isGameRunning)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgModSwitchBlockedTitle"),
                Strings.Get("DlgModSwitchGameRunningBody"),
                ConfirmTone.Info);
            return;
        }

        // An in-flight check of the previous mod is left to finish: its writeback already refuses to
        // touch the new mod's UI, and its answer is kept for that mod, so going back to it does not
        // wait for the network again. Cancelling it threw that answer away on every quick switch.

        DiagnosticLog.Write(
            $"Switching active mod profile in place: '{_updateService.Profile.Id}' -> '{target.Id}'");

        // Persist the choice — fire-and-forget so the UI thread doesn't
        // block on disk I/O for what should feel like an instant tile
        // click. We've already mutated _config.ActiveModId in memory, so
        // every code path that reads it sees the new value. The worst case
        // (process kill before the write finishes) means the launcher
        // comes up on the previous mod on next launch, which is fine —
        // not a data-loss scenario.
        _config.ActiveModId = target.Id;
        // GameLauncher caches the last-launched exe path in the GLOBAL
        // _config.GameExecutable, validated on a filename-only match. WoL and
        // the stock Asian Dynasties profile both declare
        // GameExecutable="age3y.exe", so a cached base-game path satisfies that
        // match for WoL too and the wrong game launches after a switch (play
        // AoE3, switch to WoL, PLAY -> AoE3 opened). Clear the global cache on
        // every switch so exe resolution falls back to the new mod's per-mod
        // install folder. Mirrors the clear-on-uninstall step above.
        _config.GameExecutable = "";
        _ = Task.Run(() =>
        {
            try { _config.Save(); }
            catch (Exception ex) { DiagnosticLog.Write($"Async config save after mod switch failed: {ex.Message}"); }
        });

        // Rebuild the active service + refresh all UI for the now-active profile.
        // (Shared with the install-switch path below.)
        Services.ScreenTrace.ModSwitch(fromId, target.Id, clickedAt);
        await ReloadActiveServiceAsync(isModSwitch: true);
    }

    /// <summary>
    /// Rebuilds <see cref="_updateService"/> for the currently-active mod/install
    /// and refreshes every UI surface that depends on it, then runs the async
    /// <see cref="CheckAsync"/> re-detection. Shared by <see cref="LoadModProfile"/>
    /// (mod switch) and <see cref="SwitchActiveInstallAsync"/> (install switch
    /// within the same mod). Callers MUST set <c>_config.ActiveModId</c> /
    /// the active install + clear <c>_config.GameExecutable</c> + persist BEFORE
    /// calling — this only rebuilds and repaints.
    ///
    /// <paramref name="isModSwitch"/> distinguishes the two: a MOD switch resets
    /// and re-fetches the translation index (it's per-mod), while an INSTALL
    /// switch keeps it (the index doesn't change) and only re-applies the
    /// language menu (the active translation is per-install).
    /// </summary>
    private async Task ReloadActiveServiceAsync(bool isModSwitch)
    {
        var target = _config.GetActiveProfile();
        // Where a slow switch spent its time (MODSWITCH-PHASES), written only when it was slow.
        var phaseClock = System.Diagnostics.Stopwatch.StartNew();
        var phases = new List<string>();
        long phaseTotal = 0;
        void Mark(string name)
        {
            phases.Add($"{name} {phaseClock.ElapsedMilliseconds}");
            phaseTotal += phaseClock.ElapsedMilliseconds;
            phaseClock.Restart();
        }

        // Fresh service bound to the active profile + install. The constructor
        // does a synchronous fast-path lookup of the cached install path, so
        // _updateService.InstallPath is already populated for installs seen in a
        // previous session.
        _updateService = new UpdateService(_config, target);
        Mark("service");
        UpdateAccentResources(target);
        Mark("accent");

        // Reset session caches tied to the previous service.
        _pendingDownloads = new();
        // Trust the synchronous cache check the constructor just did (avoids the
        // "Not installed → Installed" flicker). CheckAsync refines the rest.
        _modIsInstalled = !string.IsNullOrEmpty(_updateService.InstallPath);
        _warnedAboutBrokenInstall = false;
        // The status line names no mod, so a message left over from the previous one would be read
        // as being about the mod now on screen.
        ClearStatus();
        // The translation INDEX is per-mod: reset it only on a mod switch. An
        // install switch keeps the same mod's index (re-fetching would be wasted
        // work and could clear a just-fetched list).
        if (isModSwitch)
            _cachedTranslationIndex = null;

        RefreshActiveModUi();
        Mark("ui");
        // Don't wipe a live background op's progress bars on a mod/copy switch.
        MaybeResetProgressUI();
        UpdateGameUI();
        RefreshIdlePanel();
        RefreshOperationGate();   // the displayed mod may differ from the operating one now
        Mark("panels");

        if (_operatingModId != null)
        {
            // A background op is running on ANOTHER mod. Refresh the displayed mod from LOCAL
            // state only — the network CheckAsync toggles the shared _isBusy/_cts and would
            // disrupt the running op. The mod is installed (the user switched to it to play),
            // so a cached result or install-presence render is enough to make PLAY live.
            if (_checkResultCache.TryGetValue(target.Id, out var cachedB))
                ApplyCheckResult(cachedB);
            else
            {
                _modIsInstalled = !string.IsNullOrEmpty(_updateService.InstallPath);
                UpdateGameUI();
                RefreshOperationGate();
            }
        }
        else
        {
            // Re-detect install path + version + pending updates.
            await CheckAsync();
        }
        Mark("check");
        // Another switch took over while this one waited for its check: the rest belongs to the
        // mod on screen now, and that switch does it. Carrying on would put this mod's translation
        // index and language menu under the other one.
        if (!string.Equals(_updateService.Profile.Id, target.Id, StringComparison.OrdinalIgnoreCase)) return;
        RefreshModCards();
        Mark("cards");

        // Mod switch: re-fetch the per-mod translation index (gated like startup
        // so metered/offline users make no surprise network calls).
        if (isModSwitch && _config.CheckUpdatesOnStartup)
        {
            // A look at this mod's sources younger than TranslationIndexMaxAge is reused, the rule
            // the Language tab already follows: going back and forth between mods asked every
            // source again on each switch. An older one is fetched as before.
            if (_translationFetches.TryGetValue(target.Id, out var lastLook)
                && DateTime.UtcNow - lastLook.FetchedUtc < TranslationIndexMaxAge)
                _cachedTranslationIndex = lastLook.Index;
            else
            {
                try { await RefreshTranslationIndexAsync(); }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"Translation index refresh after switch failed: {ex.Message}");
                }
            }
        }

        Mark("translations");

        // Repopulate the gear menu's translation list. The active-translation
        // indicator is per-INSTALL, so this runs for BOTH switch kinds.
        try { PopulateGameLanguageMenu(); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"PopulateGameLanguageMenu after switch failed: {ex.Message}");
        }
        Mark("menu");
        if (phaseTotal >= 200)
            DiagnosticLog.Write($"MODSWITCH-PHASES  {target.Id}: {string.Join(", ", phases)} ms");
    }

    /// <summary>
    /// Switches the active mod to a DIFFERENT registered install (a second copy
    /// in another folder) without restarting. Modelled on <see cref="LoadModProfile"/>:
    /// swaps the chosen <see cref="ModInstall"/> with the active flat fields,
    /// clears the global exe cache (both copies resolve the same exe name),
    /// persists, and rebuilds the service. No-op if the id is already active or
    /// unknown.
    /// </summary>
    private async Task SwitchActiveInstallAsync(string installId)
    {
        if (string.IsNullOrEmpty(installId)) return;

        // Block switching the ACTIVE install only while THIS mod is mid-op (a switch re-reads
        // its active install). A background op on ANOTHER mod doesn't block it.
        if (DisplayedModIsOperating)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgModSwitchBlockedTitle"),
                Strings.Get("DlgModSwitchBusyBody"),
                ConfirmTone.Info);
            return;
        }
        if (_isGameRunning)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgModSwitchBlockedTitle"),
                Strings.Get("DlgModSwitchGameRunningBody"),
                ConfirmTone.Info);
            return;
        }

        var state = _config.GetActiveState();
        if (string.Equals(state.ActiveInstallId, installId, StringComparison.OrdinalIgnoreCase))
            return; // already active

        var target = state.OtherInstalls
            .FirstOrDefault(i => string.Equals(i.Id, installId, StringComparison.OrdinalIgnoreCase));
        if (target == null)
        {
            DiagnosticLog.Write(
                $"SwitchActiveInstallAsync: unknown install id '{installId}' for '{_config.ActiveModId}'.");
            return;
        }

        if (_isCheckOnly)
        {
            try { _cts?.Cancel(); } catch { /* already disposed — ignore */ }
        }

        DiagnosticLog.Write(
            $"Switching active install for '{_config.ActiveModId}': '{state.InstallPath}' -> '{target.InstallPath}'");

        // Rotate the current active install into OtherInstalls and adopt the target.
        var previousActive = state.SnapshotActive();
        state.OtherInstalls.Remove(target);
        state.OtherInstalls.Add(previousActive);
        state.AdoptInstall(target);

        // Two copies of the SAME mod resolve the same exe name, so the global exe
        // cache must be cleared or PLAY could open the other copy (same trap as a
        // mod switch).
        _config.GameExecutable = "";
        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"Config save after install switch failed: {ex.Message}"); }

        // Invalidate the session check-result cache for THIS mod before reloading.
        // The cache is keyed by mod id (shared across copies), so without this the
        // reload's CheckAsync would replay the PREVIOUS copy's result for the new
        // copy — a different install/version — and never re-detect the copy's real
        // version from its own data\ files (so a behind copy would never surface its
        // Update CTA). Dropping it forces a full re-detection on the new copy's path.
        ForgetCheckResult(_config.ActiveModId);

        await ReloadActiveServiceAsync(isModSwitch: false);
        // The active copy just changed — reflect the new folder in the hero's copy chip
        // immediately (independent of whichever render path the reload took).
        RefreshActiveCopyChip();
    }

    /// <summary>
    /// Color parser that doesn't throw on a malformed hex string in a
    /// profile — falls back to <paramref name="fallback"/> instead. Used
    /// in the tile builder so a typo in a profile's accent color can
    /// never crash the launcher at startup.
    /// </summary>
    private static System.Windows.Media.Brush SafeBrush(string color, string fallback)
    {
        try { return Brush(color); }
        catch { return Brush(fallback); }
    }

    /// <summary>
    /// Publishes the active mod's accent colour into the App-level
    /// <c>ModAccentBrush</c> / <c>ModAccentBrushHover</c> resources so
    /// the few places that genuinely want per-mod identity (the legacy
    /// HeroBanner gradient fallback, dialog confirm buttons that opt
    /// into the mod-themed look) can pick it up via DynamicResource.
    ///
    /// IMPORTANT — Redesign 3 (dorado imperial):
    /// This method used to OVERWRITE the global <c>AccentBrush</c> with
    /// the per-mod colour. That turned the entire sidebar / brand title
    /// / progress strip / dashboard hover states red whenever WoL was
    /// the active mod (AccentColor = #c8102e), making the launcher look
    /// like a permanent error banner. The visual brief from the Stitch
    /// redesign is fixed dorado for chrome, per-mod red only where it
    /// reads as decoration (banner image fallback gradient). So
    /// <c>AccentBrush</c> now stays locked to the Stitch dorado defined
    /// in Styles/Colors.xaml (#e9c176) and per-mod identity lives on a
    /// separate brush key that the visible UI only consults in a few
    /// targeted spots.
    /// </summary>
    private static void UpdateAccentResources(ModProfile profile)
    {
        var accent = ParseAccentColor(profile.AccentColor);

        if (Application.Current?.Resources["ModAccentBrush"]
                is System.Windows.Media.SolidColorBrush existing
            && existing.Color == accent)
        {
            return;
        }

        var hover = LightenColor(accent, 0.18);
        var accentBrush = new System.Windows.Media.SolidColorBrush(accent);
        var hoverBrush = new System.Windows.Media.SolidColorBrush(hover);
        accentBrush.Freeze();
        hoverBrush.Freeze();
        Application.Current!.Resources["ModAccentBrush"] = accentBrush;
        Application.Current.Resources["ModAccentBrushHover"] = hoverBrush;
    }

    private static System.Windows.Media.Color ParseAccentColor(string hex)
    {
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(hex)
                is System.Windows.Media.Color c)
                return c;
        }
        catch { }
        return System.Windows.Media.Color.FromRgb(0xC8, 0x10, 0x2E);
    }

    private static System.Windows.Media.Color LightenColor(System.Windows.Media.Color c, double amount)
    {
        double r = c.R + (255.0 - c.R) * amount;
        double g = c.G + (255.0 - c.G) * amount;
        double b = c.B + (255.0 - c.B) * amount;
        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Min(255.0, r),
            (byte)Math.Min(255.0, g),
            (byte)Math.Min(255.0, b));
    }

    /// <summary>
    /// Loads a profile's <see cref="ModProfile.BannerImage"/> URI as an
    /// <c>ImageBrush</c> ready to be assigned to a tile's background.
    /// Accepts both <c>pack://application:,,,/file</c> URIs (embedded
    /// resources, like the WoL icon) and <c>file:///</c> URIs (per-user
    /// artwork on disk). Returns null when the URI is empty, unreadable,
    /// or in a format we don't support — the caller renders the placeholder
    /// initial in that case.
    /// </summary>
    // Memo cache for loaded ImageBrush instances. Keyed by uri so repeated
    // switches to the same mod re-use the already-decoded BitmapSource
    // instead of re-running IconBitmapDecoder / BitmapImage every time.
    // Brushes are frozen at load time so they can be shared across threads
    // / UI elements without copying. Null is cached too — once we've
    // determined a uri can't be loaded, repeat probes return immediately.
    private static readonly Dictionary<string, System.Windows.Media.ImageBrush?> s_tileImageCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <remarks>
    /// <c>internal</c> so <see cref="Controls.ModIconConverter"/> can paint notification
    /// rows through the SAME cache. A second cache would be a second thing for
    /// <see cref="InvalidateTileImageCache"/> to miss when a mod replaces its icon.
    /// </remarks>
    /// <summary>The widest an icon is drawn: 80 px at 300 %. A catalog icon is often 1024 px, 4 MB
    /// decoded, and this cache keeps every one it has seen for the life of the process.</summary>
    internal const int IconDecodeWidth = 256;

    /// <summary>The strip of a mod's image across the top of a window.</summary>
    internal const int StripDecodeWidth = 1280;

    /// <param name="maxWidth">The width to decode at, for what is drawn smaller than the file. This
    /// cache lives as long as the launcher, so a picture decoded whole stays whole.</param>
    internal static System.Windows.Media.ImageBrush? TryLoadTileImage(string? uri, int maxWidth = IconDecodeWidth)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        var cacheKey = $"{uri}|{maxWidth}";
        if (s_tileImageCache.TryGetValue(cacheKey, out var cached)) return cached;
        // Decoding happens on whatever thread paints, which at startup is the UI thread.
        // The line below already said WHICH icon loaded; it never said what it cost.
        var decodeStarted = Environment.TickCount64;
        try
        {
            var sourceUri = new Uri(uri, UriKind.RelativeOrAbsolute);
            bool isHttp = uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                          || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

            // .ico files contain multiple frames at different sizes. WPF's
            // generic BitmapImage decoder often picks the smallest frame
            // (e.g. 16×16) which looks awful at 44 px. Use IconBitmapDecoder
            // explicitly so we can pick the largest frame ourselves. An http
            // .ico can't go through File.OpenRead, so it takes the generic
            // async-download branch instead.
            bool isIco = !isHttp && uri.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
            System.Windows.Media.Imaging.BitmapSource source;

            if (isIco)
            {
                using var stream = sourceUri.IsAbsoluteUri && sourceUri.Scheme == "pack"
                    ? System.Windows.Application.GetResourceStream(sourceUri)?.Stream
                    : System.IO.File.OpenRead(sourceUri.LocalPath);
                if (stream == null)
                {
                    DiagnosticLog.Write($"Mod tile image: pack stream null for '{uri}'.");
                    return null;
                }
                var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(
                    stream,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                source = decoder.Frames
                    .OrderByDescending(f => f.PixelWidth)
                    .First();
            }
            else
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                // IgnoreImageCache: WPF caches decoded bitmaps by URI across the
                // app. Without this, a catalog image REPLACED under the same file
                // name (same on-disk path, new bytes) would repaint the stale
                // bitmap. We invalidate s_tileImageCache too (see
                // InvalidateTileImageCache); this covers WPF's own per-URI cache.
                // Local files only: for a remote URL that per-URI cache is the
                // session dedupe — bypassing it would re-download per render.
                if (!isHttp)
                    bmp.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
                bmp.DecodePixelWidth = maxWidth;
                bmp.UriSource = sourceUri;
                bmp.EndInit();
                // A remote bitmap downloads async; if it fails, evict the memo so
                // the next render retries instead of serving an empty brush all
                // session (the memo caches the brush below before completion).
                if (isHttp && bmp.IsDownloading)
                    bmp.DownloadFailed += (_, _) => s_tileImageCache.Remove(cacheKey);
                source = bmp;
            }

            if (source.CanFreeze) source.Freeze();
            if (!(source is System.Windows.Media.Imaging.BitmapImage { IsDownloading: true }))
                DiagnosticLog.Write(
                    $"Mod tile image loaded: '{uri}' ({source.PixelWidth}×{source.PixelHeight}) "
                    + $"in {Environment.TickCount64 - decodeStarted} ms.");
            var brush = new System.Windows.Media.ImageBrush(source)
            {
                Stretch = System.Windows.Media.Stretch.UniformToFill,
            };
            if (brush.CanFreeze) brush.Freeze();
            s_tileImageCache[cacheKey] = brush;
            return brush;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Mod tile image load failed for '{uri}': {ex.Message}");
            s_tileImageCache[cacheKey] = null;
            return null;
        }
    }

    /// <summary>
    /// Drops the memoized brush for <paramref name="path"/> so the next
    /// <see cref="TryLoadTileImage"/> re-decodes from disk. Called when the
    /// background revalidation detects a catalog image was replaced under the
    /// same file name — the on-disk bytes changed but the path (cache key) did
    /// not, so the memo would otherwise serve the stale brush forever.
    /// </summary>
    private static void InvalidateTileImageCache(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        foreach (var key in s_tileImageCache.Keys.Where(k => k.StartsWith(path + "|", StringComparison.Ordinal)).ToList())
            s_tileImageCache.Remove(key);
    }

    // ------------------------------------------------------------------------
    // Launcher Settings — global preferences dialog (scope: the whole
    // launcher, not the active mod). The per-mod gear menu in the sidebar
    // handles mod-specific concerns.
    // ------------------------------------------------------------------------

    // Single-instance reference for the non-modal Launcher Settings
    // dialog. The dialog moved from ShowDialog() to Show() so the user
    // can keep interacting with the main window while it's open — but
    // that means we have to guard against opening a second copy on top
    // of an existing one (each Show() creates a new Window with its own
    // HWND; clicking the gear three times shouldn't yield three settings
    // windows fighting for focus).
    private LauncherSettingsDialog? _launcherSettingsDialog;

    private void LauncherSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_launcherSettingsDialog != null)
        {
            // Already open — focus + bring to front instead of opening
            // a duplicate. Activate() handles the case where the user
            // alt-tabbed away from it.
            _launcherSettingsDialog.Activate();
            return;
        }

        // NO Owner on purpose: an owned window with ShowInTaskbar=True (WPF
        // WS_EX_APPWINDOW) minimizes its owner when closed — that's the "closing
        // settings minimizes the launcher" bug. Like LobbyWindow, this is an
        // independent top-level window (its own taskbar button); Activate() below
        // brings it to front on first open.
        var dialog = new LauncherSettingsDialog(_config);
        _launcherSettingsDialog = dialog;
        dialog.OpenModSettings = mod => WithLibraryMod(mod, () => DashboardSettingsButton_Click(this, new RoutedEventArgs()));
        dialog.OpenLauncherUpdate = startNow => OpenLauncherUpdateDialog(startNow);
        dialog.ShowLauncherUpdate(_pendingLauncherUpdate?.LatestVersion);
        dialog.ShowSocial(MultiplayerView.Social);
        dialog.OpenFriends = () => MultiplayerView.OpenSocial();

        // "Limpiar caché de iconos" wipes mod-assets\ but the window stays open;
        // re-download the images live so the user doesn't see monograms until a
        // restart. activeOnly:false covers the Workshop grid too.
        dialog.AssetsCleared = () => _ = RevalidateVisibleAssetsAsync(activeOnly: false);
        dialog.AppearanceChanged = ApplyLibraryAppearance;
        // The bar moves the moment the order changes, not when Settings closes: the setting
        // applies instantly like every other one in that window.
        dialog.TabOrderChanged = () => ApplyTopTabOrder(switchToFirst: false);

        // Adding or removing a local mod.json re-merges the catalog, so the Workshop
        // shows the change while Settings is still open. force:true because the catalog
        // cache is still valid — without it the merge wouldn't re-run until the TTL.
        dialog.LocalModsChanged = () => _ = RefreshCatalogAsync(force: true);

        // "Clear translations cache" has no disk file to delete — invalidate the
        // in-memory index and re-fetch live so the list reflects the (possibly
        // just-changed) translations repo without a restart.
        dialog.TranslationsCacheCleared = () =>
        {
            _cachedTranslationIndex = null;
            _translationFetches.Clear();
            _ = RefreshTranslationIndexAsync(reportStatus: false);
        };
        // FORCED, so the request carries no If-None-Match: a check the user asked for by hand
        // must not be answered "nothing new" out of a cached 304. Returns null when the server
        // could not be reached at all, which the dialog says differently from "up to date".
        dialog.CheckLauncherUpdateRequested = async () =>
        {
            await CheckForLauncherUpdateAsync(force: true);
            // Null means "no answer" — offline, timed out, or an HTTP error — which the dialog
            // says differently from "up to date". Offline alone missed the other two.
            return ConnectivityState.IsOffline || _lastLauncherCheckFailed
                ? null
                : _pendingLauncherUpdate != null;
        };
        // "Uninstall from this PC": what would make removing the launcher NOW wrong, and the way
        // out that lets OnClosing still say "not yet" — see DescribeSelfUninstallBlocker.
        dialog.SelfUninstallBlocker = DescribeSelfUninstallBlocker;
        // "Set it up by hand…": the room's setup window, for the mod open in the Library.
        dialog.OpenLanHelperSetup = () =>
        {
            var profile = _updateService.Profile;
            var installPath = _config.GetState(profile.Id).InstallPath;
            if (string.IsNullOrEmpty(installPath) && profile.IsStockGame)
                installPath = GameLauncher.FindAoe3InstallRoot(_config);
            var exe = GameLauncher.Find(_config, installPath, profile, trustConfigCache: false);
            if (exe == null)
            {
                ThemedConfirmDialog.Notice(dialog, Strings.Get("DlgSettingsLanHelperManual"),
                    Strings.Format("DlgSettingsLanHelperNoGame", profile.DisplayName));
                return;
            }
            var active = LanHelperSetupDialog.ShowFor(dialog, profile, exe, null);
            if (active && Services.Multiplayer.LanHelperService.Probe(exe) == Services.Multiplayer.LanHelperState.Installed)
            {
                _config.LanHelperChoice = true;
                _config.LanAutoEntry = true;
                var folder = System.IO.Path.GetDirectoryName(exe)!;
                if (!_config.LanHelperFolders.Any(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)))
                    _config.LanHelperFolders.Add(folder);
                _config.Save();
            }
        };
        // "Show my ELO": the server's switch, read from the signed-in player's standing.
        dialog.CurrentRatingPrivate = () => MultiplayerView.RatingPrivateNow;
        dialog.SetRatingVisible = show => MultiplayerView.SetRatingVisibleAsync(show);
        dialog.InitRatingVisibility();
        dialog.ExitLauncher = () =>
        {
            RequestHardExit();
            return _windowClosed;
        };

        // Closed (fires for Save, Cancel, ✕, Esc, and Alt+F4) is the
        // single rendezvous point for post-dialog refresh. ChangesSaved
        // is the replacement for the old DialogResult — true only when
        // the user clicked Save and the dialog persisted its changes.
        dialog.Closed += (_, _) =>
        {
            // Race guard: if the user closed THIS dialog and a new one
            // has since been opened, don't clobber the new reference.
            if (ReferenceEquals(_launcherSettingsDialog, dialog))
                _launcherSettingsDialog = null;

            if (!dialog.ChangesSaved) return;

            // The dialog already applied the language change live (via
            // Strings.SetLanguage), persisted the config, and pushed the
            // autostart registration. Refresh anything that depends on
            // catalog repo / language that might not be wired through
            // events yet.
            RefreshIdlePanel();
            UpdateGameUI();
            // The translation sources may have changed (Settings edits the same list the
            // Language tab does). Forget every mod's last look and re-read the active one, then
            // hand the fresh cards to an open Properties window.
            _translationFetches.Clear();
            _ = RefreshTranslationsAndLanguageTabAsync();
            // Re-order the nav bar if the user changed the tab order in
            // the Interface section. switchToFirst:false so we don't
            // yank them off their current tab just for saving settings —
            // the "first tab opens" rule only applies at launch.
            ApplyTopTabOrder(switchToFirst: false);
            // The tray tooltip + menu labels follow the launcher language;
            // re-localise them so the user sees their new choice if they
            // right-click the tray icon.
            RefreshTrayLabels();
            // Tray icon's visibility depends on MinimizeToTray /
            // ShowToastNotifications — both may have flipped in the
            // dialog. Recompute so the icon appears/disappears from the
            // notification area without needing a restart.
            UpdateTrayIconVisibility();
        };

        dialog.Show();
        dialog.Activate(); // ownerless → ensure it comes to front on first open
    }

    // ------------------------------------------------------------------------
    // System tray — used when the user has MinimizeToTray enabled and
    // closes the main window. Code lives here (not in a service) because
    // it touches WPF Window state, dispatcher, and the TrayIcon control
    // directly — pulling it out would require routing events back through
    // the window anyway.
    // ------------------------------------------------------------------------

    /// <summary>
    /// Set to true whenever something has decided "this Close is a real
    /// exit, not a close-to-tray hide". Read by <see cref="OnClosing"/> to
    /// bypass the <see cref="LauncherConfig.CloseToTray"/> interception.
    /// STATIC on purpose: two real-exit paths live OUTSIDE MainWindow
    /// (self-update relaunch in <c>LauncherUpdateDialog</c>, self-install
    /// relaunch in <c>SelfInstallService</c>) and must be able to signal a
    /// hard exit before calling <c>Application.Current.Shutdown()</c> —
    /// otherwise OnClosing would divert that shutdown into the tray and the
    /// relaunch would hang (the single-instance guard blocks the new copy).
    /// Invariant: every intentional <c>Shutdown()</c> sets this first.
    /// Drivers:
    ///   * Tray menu → Exit / brand menu → Exit
    ///   * Game launched while CloseLauncherOnGameStart is on
    ///   * Elevated relaunch (install / update)
    ///   * Self-update / self-install relaunch
    /// </summary>
    internal static bool HardExitRequested;

    /// <summary>
    /// Window.OnClosing override (wired up in the constructor). When
    /// <see cref="LauncherConfig.CloseToTray"/> is on (default), swallow the
    /// close request and hide the window to the tray instead, leaving the
    /// tray icon as the way back (and its → Exit as the way out). When the
    /// user turned it off, fall through to the conventional close.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // _config is null when the constructor threw before loading it — which is what a
        // failed InitializeComponent does, since the dispatcher handler logs and lets the
        // app limp on. Closing that half-built window then raised a NullReferenceException
        // here, and THAT crash is the one the user reported: it buried the real error.
        // A window with no config has nothing to keep resident, so close normally.
        if (!HardExitRequested && _config != null && _config.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            MaybeShowClosedToTrayHint();
            return;
        }

        // The game is OVER and the launcher is still sending the result. Quitting here used
        // to lose the report entirely — the exit chain is queued on the UI thread this method
        // tears down — and the dialog's only offer was to throw it away. Now the exit is
        // DEFERRED: cancel this close, let the chain finish (bounded by the room's own
        // ResultGraceSeconds ceiling), and close by ourselves the moment it is settled. The
        // tray balloon is what tells the player their click was heard.
        if (!_closingAfterResult && MultiplayerView?.IsFinishingResult == true)
        {
            e.Cancel = true;
            _closingAfterResult = true;
            DiagnosticLog.Write("MainWindow.OnClosing: deferring the exit until the match result is sent.");
            // It answers the player's own close, so "Do not disturb" lets it through.
            ShowToast(Strings.Get("TrayFinishingResultTitle"), Strings.Get("TrayFinishingResultBody"),
                bypassDoNotDisturb: true);
            MultiplayerView.CloseWhenResultSettled(() => Dispatcher.InvokeAsync(RequestHardExit));
            return;
        }

        // Active multiplayer match? Ask before terminating — closing
        // the launcher kills AoE3 and (for hosts) drops every peer
        // mid-game. The dialog handles the cancel-broadcast cleanly
        // so we don't orphan room state on the Worker.
        try
        {
            if (MultiplayerView?.IsMatchActive == true)
            {
                // SYNCHRONOUS, with nothing awaited inside: OnClosing must have the answer before
                // it returns. It used to block on an async version with a ten-second Wait whose
                // "yes" branch awaited a continuation needing this very thread — so it froze for
                // ten seconds and then CANCELLED the close it had just been told to make. That is
                // also why it stays a MessageBox while the lobby's own leave confirmation is an
                // MpAlertOverlay: an in-app overlay can only be awaited.
                //
                // The MessageBox pumps messages, so the tray menu stays clickable behind it: the
                // flag makes a second Exit wait for this answer instead of re-entering a closing
                // window (see RequestHardExit).
                bool quit;
                _closingInProgress = true;
                try { quit = MultiplayerView.ConfirmCloseDuringMatch(); }
                finally { _closingInProgress = false; }
                if (!quit)
                {
                    e.Cancel = true;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MainWindow.OnClosing: in-match confirm failed — {ex.Message}");
            // Fall through and let the close happen anyway — we'd
            // rather close than soft-lock the user out of the X.
        }
        // Real close — persist size/position/tab so the next launch comes
        // up where the user left it.
        SaveWindowState();

        // The Hardcodet TaskbarIcon creates a hidden Win32 window for
        // its shell-notification message loop. With WPF's default
        // ShutdownMode=OnLastWindowClose that hidden window would keep
        // the process alive even after MainWindow is gone — and the
        // user would see `Aoe3ModLauncher` stuck in Task Manager at
        // 0% CPU. App.xaml already sets ShutdownMode=OnMainWindowClose
        // to fix that; disposing the tray icon here is a belt-and-
        // suspenders so the icon also vanishes from the system tray
        // immediately rather than after Windows polls for it.
        try { TrayIcon?.Dispose(); } catch { /* shutdown path */ }

        // Polite multiplayer teardown — REST /leave so the Worker
        // marks the lobby `closed` and notifies other members.
        //
        // IMPORTANT: we run the leave on Task.Run, NOT directly on
        // the UI thread. `LeaveCurrentLobbyAsync` awaits HttpClient
        // which by default captures the current SynchronizationContext
        // for its continuations. If we blocked the UI thread on
        // GetResult(), the HTTP continuation would queue back onto
        // the (blocked) UI thread → classic deadlock. The user would
        // see the launcher freeze instead of closing.
        //
        // Task.Run runs the work on a thread-pool thread whose
        // SyncContext is null, so the continuations resume there
        // safely. We then Wait() with a tight 600 ms cap — long
        // enough to flush one HTTPS POST in normal conditions,
        // short enough not to feel hangy on a flaky network.
        try
        {
            var session = _multiplayerSession;
            if (session.Lobby != Services.Multiplayer.MultiplayerSession.LobbyStatus.Idle
                && session.CurrentLobbyId != null)
            {
                // 2 s, up from 550 ms: this leave is the WALKOUT the server scores a deliberate
                // exit on, and it raced the shutdown so closely that a slow link lost it — after
                // which the socket drop still said "gone", but ten seconds later than the truth.
                var leaveTask = Task.Run(async () =>
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(2000));
                    await session.LeaveCurrentLobbyAsync(cts.Token, "the launcher is closing").ConfigureAwait(false);
                });
                leaveTask.Wait(TimeSpan.FromMilliseconds(2200));
            }
        }
        catch (Exception ex) { DiagnosticLog.Write($"MP graceful leave: {ex.Message}"); }

        // Dispose is also fire-and-forget on the thread pool so it
        // never blocks the close.
        try { _ = Task.Run(async () => await _multiplayerSession.DisposeAsync().ConfigureAwait(false)); }
        catch (Exception ex) { DiagnosticLog.Write($"MP session dispose: {ex.Message}"); }

        base.OnClosing(e);

        // Last-resort guarantee that the process exits even if a
        // background thread we don't control (cloudflared HTTPS keep-
        // alive, a leftover Hardcodet timer) tried to keep it pinned.
        // OnLastWindowClose alone has been observed to miss this on
        // Windows 11 when third-party UI libraries register hidden
        // windows; an explicit Shutdown closes that gap.
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>
    /// Restores window dimensions, position, maximised flag and the last
    /// active tab from config. Called from the constructor right after
    /// the config loads so the window paints at the saved geometry on
    /// first frame. Off-screen saved positions get clamped to the primary
    /// screen so a vanished secondary monitor doesn't strand the window.
    /// </summary>
    private void RestoreWindowState()
    {
        if (_config.WindowWidth >= MinWidth) Width = _config.WindowWidth;
        if (_config.WindowHeight >= MinHeight) Height = _config.WindowHeight;

        if (_config.WindowLeft.HasValue && _config.WindowTop.HasValue)
        {
            var screen = SystemParameters.WorkArea;
            var l = _config.WindowLeft.Value;
            var t = _config.WindowTop.Value;
            bool onScreen =
                l + Width > screen.Left + 40 &&
                l < screen.Right - 40 &&
                t + 40 < screen.Bottom &&
                t >= screen.Top - 8;
            if (onScreen)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l;
                Top = t;
            }
        }

        if (_config.WindowMaximized)
            WindowState = WindowState.Maximized;

        _activeTab = _config.LastActiveTab switch
        {
            "Changelog" => ContentTab.Changelog,
            "Ayuda" => ContentTab.Ayuda,
            _ => ContentTab.Noticias,
        };
    }

    /// <summary>
    /// Snapshot the current window geometry + active tab into the config
    /// and flush to disk. Uses RestoreBounds when maximised so the saved
    /// W/H/Left/Top describe the un-maximised window — restoring then sets
    /// the geometry first and the maximised flag second.
    /// </summary>
    private void SaveWindowState()
    {
        // Started into the tray and never opened: the window is still parked at -8000,
        // Normal, and none of that is the user's. Saving it would put the next ordinary
        // launch off every screen. Nothing changed, so there is nothing to save.
        if (Services.TrayStartParking.IsParked(this))
        {
            DiagnosticLog.Write("Save window state: skipped — window still parked, never shown.");
            return;
        }

        var bounds = WindowState == WindowState.Maximized
            ? RestoreBounds
            : new System.Windows.Rect(Left, Top, Width, Height);

        if (!double.IsNaN(bounds.Width) && bounds.Width > 0)
            _config.WindowWidth = bounds.Width;
        if (!double.IsNaN(bounds.Height) && bounds.Height > 0)
            _config.WindowHeight = bounds.Height;
        if (!double.IsNaN(bounds.Left)) _config.WindowLeft = bounds.Left;
        if (!double.IsNaN(bounds.Top)) _config.WindowTop = bounds.Top;
        _config.WindowMaximized = WindowState == WindowState.Maximized;
        _config.LastActiveTab = _activeTab.ToString();

        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"Save window state failed: {ex.Message}"); }
    }

    /// <summary>
    /// The tray-start hide, and it lives HERE — called by <c>App.ShowMainWindow</c> the instant
    /// <c>Show()</c> returns — rather than in the <c>Loaded</c> handler where it used to be.
    ///
    /// <para><b>Loaded runs INSIDE <c>Window.Show()</c>.</b> WPF creates the HWND and raises
    /// Loaded before it issues its own native <c>ShowWindow</c>, so hiding from there ran a
    /// nested show-helper, drove WPF's visibility back to hidden, and then let the outer
    /// <c>Show()</c> fire a now-stale <c>ShowWindow</c> at a window WPF believed was hidden.
    /// <c>TrayStartParking</c> correctly read that as a show nobody asked for — its log named
    /// <c>App.OnStartup</c> — and answered with a raw <c>SW_HIDE</c>. After that WPF said
    /// visible while the HWND had no <c>WS_VISIBLE</c>, <c>Show()</c> early-returned for ever,
    /// and the tray icon could never open the launcher again. A user's log has eleven clicks in
    /// three minutes, every one of them answered with <c>visible=True … native=hidden</c>.</para>
    ///
    /// <para>Nothing flashes: the window is parked off every monitor, and no message pump runs
    /// between <c>Show()</c> returning and this call.</para>
    /// </summary>
    internal void HideToTrayAtStartup()
    {
        DiagnosticLog.Write("Started with --minimized: hiding to tray at launch.");

        // And it STAYS parked — geometry and saved state come back in ShowFromTray, right
        // before the Show() somebody asked for. A hidden window left at its real position with
        // a deferred Maximized is what came back as a black full-screen window when something
        // outside WPF showed it.
        if (Services.TrayStartParking.IsParked(this))
        {
            DiagnosticLog.Write(
                $"Tray start: composed {ActualWidth:0}x{ActualHeight:0} DIP off-screen; "
                + "stays parked until first shown.");
        }

        HideToTray();
    }

    /// <summary>
    /// Hide the main window and surface the tray icon. Called from the
    /// Closing handler when MinimizeToTray is on. Idempotent — calling
    /// twice in a row is a no-op.
    /// </summary>
    private void HideToTray()
    {
        // The profile window is ownerless and ShowInTaskbar, so hiding the launcher does not
        // take it with it — it would sit on the desktop with the launcher apparently closed.
        // LobbyWindow deliberately keeps that property (a match is live and that is the
        // point); a profile page has no such claim.
        MultiplayerView?.CloseProfileWindow();
        Hide();
        TrayIcon.Visibility = Visibility.Visible;
        RefreshTrayLabels();
    }

    /// <summary>
    /// Recomputes the tray icon's visibility from the current settings.
    /// Visible when either MinimizeToTray is on (so the user can restore
    /// after closing) or ShowToastNotifications is on (so the launcher
    /// has an icon attached to fire balloon tips from). Hidden when both
    /// are off — no point cluttering the user's tray.
    ///
    /// Safe to call anytime: it doesn't toggle a tray icon that's
    /// currently being used to keep a hidden window discoverable, because
    /// HideToTray flips Visibility to Visible directly and only "Exit"
    /// from the tray menu shuts the icon down.
    /// </summary>
    private void UpdateTrayIconVisibility()
    {
        bool keepResident = _config.MinimizeToTray || _config.ShowToastNotifications || _config.CloseToTray;
        // If the window is currently hidden (we're sitting in the tray),
        // never hide the icon — the user would have no way back.
        if (!IsVisible) keepResident = true;
        TrayIcon.Visibility = keepResident ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Show a system-tray balloon notification — used at the tail end of
    /// install / update operations. Suppressed when:
    ///   * The user disabled notifications in Launcher Settings.
    ///   * The main window is visible and active — the user can already
    ///     see whatever the launcher is reporting in its own UI.
    ///   * The tray icon isn't visible (because both MinimizeToTray and
    ///     ShowToastNotifications are off, so there's no surface to
    ///     attach a balloon to). In that case the user opted out.
    ///
    /// The balloon uses Windows' built-in info icon. Hardcodet's
    /// TaskbarIcon falls back to a plain notification on systems where
    /// balloons are disabled by group policy.
    /// </summary>
    /// <summary>
    /// Routes an <see cref="Controls.AppToast"/> card to the surface the user can
    /// actually see: inside the window when they are looking at it, and on the DESKTOP
    /// (<see cref="Controls.DesktopToastWindow"/>) when the window is minimised, in the
    /// tray, or behind another app. Suppressed entirely while a game is running.
    ///
    /// <para>It used to always draw in-window and additionally fire a tray balloon. That
    /// balloon is easily dropped by Windows and — the real problem — cannot carry the
    /// card's action buttons, so a "new room" notification arrived without its Join.</para>
    ///
    /// <para>Called by the multiplayer surface (new-room + invite notifications) via the
    /// <c>showAppToast</c> callback wired in <see cref="MultiplayerView"/>.Attach.</para>
    /// </summary>
    public void ShowAppToast(Controls.AppToast.ToastOptions opts)
    {
        if (opts == null) return;
        Dispatcher.Invoke(() =>
        {
            bool userIsLooking = IsVisible && WindowState != WindowState.Minimized && IsActive;
            // A MULTIPLAYER game counts too: _isGameRunning is only ever set by the dashboard's
            // PLAY, so a desktop card used to pop over a multiplayer match.
            bool gameRunning = _isGameRunning || MultiplayerView?.IsGameRunning == true;

            // "Do not disturb" is decided FIRST, so it silences a card in the window as well as
            // on the desktop. PreferDesktop skips the in-window branch on purpose — see
            // ToastOptions. An invite is worth interrupting for wherever the eyes are; "a room
            // opened" is not.
            switch (Services.ToastRouting.Decide(
                _config?.DoNotDisturb == true, opts.Cause, userIsLooking, opts.PreferDesktop, gameRunning))
            {
                case Services.ToastRoute.SuppressedDoNotDisturb:
                    // The bell still records whatever has an entry there; only the pop-up goes.
                    DiagnosticLog.Write($"AppToast '{opts.Title}' suppressed — do not disturb.");
                    return;

                case Services.ToastRoute.InWindow:
                    Controls.AppToast.Show(ToastHost, opts);
                    DiagnosticLog.Write($"AppToast '{opts.Title}' → in-window.");
                    return;

                case Services.ToastRoute.SuppressedGameRunning:
                    // Never float a topmost window over a running game: it can minimise AoE3
                    // out of full-screen, and a room invite is useless mid-match anyway.
                    DiagnosticLog.Write($"AppToast '{opts.Title}' suppressed — game running.");
                    return;
            }

            // Minimised, sitting in the tray, or buried behind another app: put the SAME
            // card on the desktop. It used to fall back to a tray balloon, which Windows
            // drops easily and — the real problem — cannot carry the Join button, so the
            // notification lost the only thing that made it actionable.
            //
            // ONE surface per event: the in-app card is deliberately NOT also added, or
            // restoring the window shortly after would surface a stale duplicate.
            Controls.DesktopToastWindow.Show(opts);
            DiagnosticLog.Write($"AppToast '{opts.Title}' → desktop popup.");
        });
    }

    /// <param name="bypassDoNotDisturb">The balloon ANSWERS the player (closing the window while a
    /// result is still being sent) rather than bringing news, so "Do not disturb" lets it through.</param>
    private void ShowToast(string title, string message, bool bypassDoNotDisturb = false)
    {
        // If the user is looking at the launcher (window visible and not minimised), they
        // already see whatever we'd put in a toast — toasts are about catching attention away
        // from the window. The tray icon must be visible (resident in the notification area)
        // for ShowBalloonTip to render: Hardcodet attaches the balloon to the icon, not to the
        // window. And "Do not disturb" silences every balloon that is news; the bell entry the
        // balloon belongs to is recorded regardless.
        bool userIsLooking = IsVisible
            && WindowState != WindowState.Minimized
            && IsActive;
        if (!Services.ToastRouting.ShouldShowBalloon(
                _config.ShowToastNotifications, _config.DoNotDisturb, bypassDoNotDisturb,
                userIsLooking, TrayIcon.Visibility == Visibility.Visible))
        {
            if (_config.DoNotDisturb && !bypassDoNotDisturb && _config.ShowToastNotifications)
                DiagnosticLog.Write($"Tray balloon '{title}' suppressed — do not disturb.");
            return;
        }

        try
        {
            TrayIcon.ShowBalloonTip(
                title,
                message,
                Hardcodet.Wpf.TaskbarNotification.BalloonIcon.Info);
        }
        catch (Exception ex)
        {
            // ShowBalloonTip can throw on some locked-down systems where
            // notifications are policy-disabled. Silent fail — the user
            // explicitly enabled this and we don't have a better place to
            // surface the error.
            DiagnosticLog.Write($"ShowToast failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Restore + foreground the window from OUTSIDE MainWindow — used by the
    /// single-instance handoff when the user relaunches the .exe while the
    /// launcher sits in the tray (App forwards a "show" command over the pipe),
    /// and by the deep-link dispatch so a join link also un-hides a tray window.
    /// Reuses <see cref="ShowFromTray"/> (idempotent).
    /// </summary>
    public void BringToForeground() => ShowFromTray();

    /// <summary>
    /// The work that only makes sense once somebody is looking at the window.
    ///
    /// <para>Idempotent, and called from both places the window can first appear: the
    /// Loaded handler of an ordinary launch, and <see cref="ShowFromTray"/> for one that
    /// went straight to the tray at logon.</para>
    ///
    /// <para><b>What is in here and why.</b> The news panel and the five-minute asset poll
    /// both paint a window — <c>RevalidateVisibleAssetsAsync</c> is named for what it
    /// revalidates — and an auto-started launcher was doing both for hours behind a hidden
    /// window. What is deliberately NOT in here is anything the feature actually promises:
    /// the update checks, the presence socket that makes friends see you connected, and the
    /// 90-second room notifier are the REASON the launcher sits in the tray. Moving those
    /// would not make the background lighter, it would make it pointless.</para>
    /// </summary>
    private void EnsureForegroundWorkStarted()
    {
        if (_foregroundWorkStarted) return;
        _foregroundWorkStarted = true;

        _ = RefreshNewsAsync();
        EnsureBackgroundPollStarted();
        _ = PrefetchInstalledChecksAsync();
    }

    /// <summary>
    /// Checks every installed mod once, in the background, so the FIRST switch to each one
    /// shows its version and state at once instead of after its network check (0.3-3.4 s
    /// measured; the window itself redraws in ~40 ms either way). The answer goes into the
    /// same <see cref="_checkResultCache"/> a second visit already reads.
    ///
    /// <para>Visible-window work only (started from <see cref="EnsureForegroundWorkStarted"/>):
    /// a launcher in the tray has nobody switching mods. One mod at a time, after the startup
    /// check has settled, never during an operation or a game, and under the same
    /// <c>CheckUpdatesOnStartup</c> opt-out as every other check. The requests are the ones
    /// the switch would have made anyway, only earlier.</para>
    /// </summary>
    private async Task PrefetchInstalledChecksAsync()
    {
        if (_checkPrefetchStarted || !_config.CheckUpdatesOnStartup) return;
        _checkPrefetchStarted = true;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int kept = 0;
            foreach (var profile in ModRegistry.All.ToList())
            {
                if (profile.IsStockGame) continue;   // its check is local and already instant
                if (!_config.Mods.TryGetValue(profile.Id, out var state)
                    || string.IsNullOrEmpty(state.InstallPath)) continue;
                if (string.Equals(profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (_checkResultCache.ContainsKey(profile.Id)) continue;

                // Wait out an operation or a game rather than compete with it for the disk.
                while ((_isBusy && !_isCheckOnly) || _isGameRunning || MultiplayerView?.IsGameRunning == true)
                    await Task.Delay(TimeSpan.FromSeconds(15));
                if (ConnectivityState.IsOffline) return;

                var pathAtStart = state.InstallPath;
                int epoch = _checkCacheEpoch;
                UpdateService.CheckResult result;
                try
                {
                    result = await new UpdateService(_config, profile).CheckAsync();
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"Check prefetch failed for '{profile.Id}': {ex.Message}");
                    continue;
                }

                if (result.Degraded || epoch != _checkCacheEpoch) continue;
                if (!ModState.PathEquals(state.InstallPath, pathAtStart)) continue;
                if (string.Equals(profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (_checkResultCache.TryAdd(profile.Id, result)) kept++;
            }
            if (kept > 0)
                DiagnosticLog.Write($"Check prefetch: {kept} installed mod(s) ready in {watch.ElapsedMilliseconds} ms.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Check prefetch stopped: {ex.Message}");
        }
    }

    /// <summary>
    /// The periodic poll: catalog refresh, image revalidation, and the notification sweep.
    ///
    /// <para><b>Separate from <see cref="EnsureForegroundWorkStarted"/> on purpose.</b> That
    /// method is gated on <c>!App.StartMinimized</c> because news and image revalidation are
    /// work for a window somebody is looking at. The notification sweep is the opposite: a
    /// launcher sitting in the tray is exactly where a notification has to arrive, and while
    /// this timer lived inside the foreground gate, a launcher started minimised at logon
    /// never armed it at all — it told the user nothing until they opened the window, which
    /// is the moment they no longer needed to be told.</para>
    ///
    /// <para>The one piece that IS visible-only stays visible-only: the asset revalidation
    /// below still waits for the window to have been shown.</para>
    ///
    /// <para>Periodic: 5 min aligns with raw.githubusercontent's CDN cache, so polling faster
    /// would not see changes any sooner.</para>
    /// </summary>
    private void EnsureBackgroundPollStarted()
    {
        if (_catalogPollTimer != null) return;
        if (!_config.CheckUpdatesOnStartup) return;

        _catalogPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _catalogPollTimer.Tick += async (_, _) =>
        {
            _pollTickCount++;
            if (_pollTickCount % 3 == 0)
                await MaybeForceCatalogRefreshAsync();
            // Images are for eyes. Nobody is looking at a tray icon, nor at a minimized window; and
            // coming back to the window asks for them (the Activated hook).
            if (_foregroundWorkStarted && IsVisible && WindowState != WindowState.Minimized)
                await RevalidateVisibleAssetsAsync(activeOnly: true);
            // Every tick, the central feed: one conditional GET that answers nothing when nothing
            // changed. Every 6th (~30 min), all of the sweep, with what is asked of GitHub: the
            // feed's fallback, and the sources the feed does not know of.
            if (_pollTickCount % 6 != 0) await SweepInstalledModsForNotificationsAsync(whole: false);
            else
            {
                // The active mod's translations too: a translator the player follows may publish
                // while the launcher sits in the tray for days, and the sweep below skips the
                // active mod on purpose.
                await RefreshTranslationIndexAsync();
                await SweepInstalledModsForNotificationsAsync(whole: true);
                // The launcher's own update, while open (2026-11-18): it used to be noticed only at
                // the next start. ETag-conditional, so an unchanged release costs nothing.
                if (Services.LauncherUpdateGate.ShouldCheckPeriodically(_config.CheckUpdatesOnStartup,
                        ConnectivityState.IsOffline, _pendingLauncherUpdate != null,
                        _isGameRunning || MultiplayerView.IsGameRunning))
                {
                    DiagnosticLog.Write("Periodic launcher update check.");
                    await CheckForLauncherUpdateAsync();
                }
            }
        };
        _catalogPollTimer.Start();
    }

    private bool _foregroundWorkStarted;

    /// <summary>
    /// Bring the window back into view. Restores from minimised state if
    /// needed and gives it focus.
    /// </summary>
    private void ShowFromTray([System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        // Named, because "the window appeared and nobody said why" is how the black-window
        // report started: the log showed it hide to the tray at logon and showed nothing at
        // all for the ninety seconds before it was on screen again.
        DiagnosticLog.Write(
            $"ShowFromTray from '{caller}' (visible={IsVisible}, state={WindowState}; "
            + Services.TrayStartParking.DescribeNative(this) + ").");

        // A logon start left the window parked off-screen at Normal size. This is the first
        // time anybody asked to see it, so the saved geometry — and the saved maximized
        // state — go back now, before Show() picks its ShowWindow command from them.
        if (Services.TrayStartParking.Unpark(this))
        {
            DiagnosticLog.Write(
                $"ShowFromTray: unparked to {Left:0}×{Top:0}, state={WindowState}.");
        }

        // The scope says outright what the guard used to infer from Visibility: this show is
        // WPF's own, so the WM_SHOWWINDOW it raises must never be re-hidden.
        using (Services.TrayStartParking.EnterWpfShow(this)) Show();

        // And then check that it actually WORKED. WPF short-circuits Show() while it believes
        // the window is already shown, so if its idea of visibility and the HWND's have drifted
        // apart, every click on the tray icon is a silent no-op and the launcher can never be
        // opened again. One probe, and a no-op whenever nothing is wrong.
        Services.TrayStartParking.ReconcileVisibility(this, nameof(ShowFromTray));

        // First time the window is actually looked at, in a session that may have started
        // hidden at logon: this is where the news and the asset poll begin.
        EnsureForegroundWorkStarted();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        // The frame, explicitly. A window that spent the session hidden can come back with
        // the custom chrome laid out against the frame it had when it was hidden — which is
        // the black window with no title bar. One message, and a no-op when nothing is wrong.
        Services.TrayStartParking.ForceFrameChange(this);
        // Reliably pull the window to the FRONT on a single click. A hidden
        // WPF window's Activate() alone frequently loses to Windows' foreground
        // lock (the window comes back but stays behind others / flashes in the
        // taskbar). The Topmost on→off nudge is the standard idiom to win the
        // foreground without permanently pinning the window on top.
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        // The tray icon stays visible so the user can re-hide via Close;
        // hiding it on restore would force them to discover the close-to-
        // tray flow over and over. Their preference, sticky behaviour.
    }

    /// <summary>
    /// Update the tray tooltip + context-menu labels from the current
    /// localisation table. Called on construction, language change, and
    /// after the Settings dialog closes.
    /// </summary>
    private void RefreshTrayLabels()
    {
        TrayIcon.ToolTipText = WarsOfLibertyLauncher.Localization.Strings.Get("TrayTooltip");
        TrayMenuShow.Header = WarsOfLibertyLauncher.Localization.Strings.Get("TrayMenuShow");
        TrayMenuExit.Header = WarsOfLibertyLauncher.Localization.Strings.Get("TrayMenuExit");
    }

    // ------------------------------------------------------------------------
    // Notification bell (Steam-style). The backing store is _notifications
    // (Services/NotificationCenter); these methods own the UI: badge, dropdown
    // panel, and click navigation. What makes it noticed is in MainWindow.Bell.cs.
    // ------------------------------------------------------------------------

    /// <summary>The bell's tile and its open panel, as the notices are now. Cheap: called on every
    /// <c>Changed</c>.</summary>
    private void RefreshNotificationBadge()
    {
        var open = NotificationHost.Visibility == Visibility.Visible;
        var unread = NotificationView.Unread(BellPanelItems);
        DressBarTile(NotificationBellButton, NotificationBadge, NotificationCount, unread, open,
            new Thickness(0), new Thickness(10, 0, 7, 0), steady: NothingMoves);
        System.Windows.Automation.AutomationProperties.SetName(NotificationBellButton, BarTip("NotifBellTooltip", online: 0, unread));
        if (open) NotificationPanelView.Show(BellPanelItems);
        if (open || unread == 0) NotificationBubble.Hide();
        RefreshBell();
    }

    /// <summary>Localised labels for the bell tooltip + panel chrome.</summary>
    /// <summary>
    /// The bell's tooltip, with how many are new and a second line while "Do not disturb" holds the pop-ups back — so a
    /// player who forgot it was on is told why nothing pops up, instead of reporting it broken.
    /// Re-read every time the tooltip opens, because the setting applies the moment it changes.
    /// </summary>
    private string BellTooltipText()
        => BarTip("NotifBellTooltip", online: 0, NotificationView.Unread(_notifications.Items))
           + (_config.DoNotDisturb ? "\n" + Strings.Get("NotifBellDoNotDisturb") : "");

    private void RefreshNotificationLabels()
    {
        RefreshSocialButton();
        NotifToolTip.Content = BellTooltipText();
    }

    /// <summary>
    /// Maps a notification to one of the SEMANTIC feedback sounds.
    ///
    /// <para>Grouped by what the user needs to know, not one tone per kind: eight short
    /// tones are indistinguishable in practice, and the installed-mods sweep can raise
    /// several notifications back to back. "Something finished" is worth its own sound;
    /// everything else is a heads-up and shares the existing notify tone.</para>
    /// </summary>
    private static Services.SoundService.SoundKind SoundForNotification(NotificationKind kind) => kind switch
    {
        NotificationKind.Installed or NotificationKind.UpdateFinished or NotificationKind.AchievementUnlocked
            => Services.SoundService.SoundKind.Success,
        _ => Services.SoundService.SoundKind.Notification,
    };

    /// <summary>
    /// The Friends tile's icon shakes once when something new arrives: the badge carries the unread
    /// state. The bell has a way of its own (<see cref="ShakeBell"/>).
    /// </summary>
    private static void ShakeTile(System.Windows.Media.RotateTransform icon)
    {
        var shake = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(1300),
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        void Key(double angle, double ms) => shake.KeyFrames.Add(
            new System.Windows.Media.Animation.EasingDoubleKeyFrame(
                angle, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        Key(0, 0); Key(-18, 90); Key(15, 220); Key(-11, 360);
        Key(7, 500); Key(-4, 640); Key(0, 800);
        icon.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, shake);
    }

    private void NotificationBell_Click(object sender, RoutedEventArgs e)
    {
        SetNotificationPanelOpen(NotificationHost.Visibility != Visibility.Visible);
    }

    /// <summary>
    /// True if <paramref name="node"/> is <paramref name="ancestor"/> or sits underneath it.
    ///
    /// <para><b>NOT a pure visual-tree walk, and that is the whole point.</b> Its only caller
    /// hands it a mouse event's <c>OriginalSource</c>, and when the click lands on text that is
    /// a <see cref="System.Windows.Documents.Run"/> - a <c>ContentElement</c>, which is not in
    /// the visual tree at all. <c>VisualTreeHelper.GetParent</c> does not return null for one:
    /// it THROWS. From a <c>PreviewMouseDown</c> handler on the window that exception reaches
    /// <c>DispatcherUnhandledException</c>, so opening the notification bell and then clicking
    /// on any label closed the launcher. It is in a shipped crash log.</para>
    ///
    /// <para>So a content element is stepped over to whatever hosts it - the TextBlock, for a
    /// Run - and the walk carries on up the visual tree from there. Giving up at the first
    /// non-Visual would stop the crash and introduce a quieter bug in its place: a click on the
    /// bell's own caption would read as a click OUTSIDE the bell.</para>
    /// </summary>
    internal static bool IsWithin(DependencyObject? node, DependencyObject ancestor)
    {
        while (node != null)
        {
            if (ReferenceEquals(node, ancestor)) return true;

            if (node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
            {
                node = System.Windows.Media.VisualTreeHelper.GetParent(node);
            }
            else if (node is FrameworkContentElement content)
            {
                // Parent for a Run inside a TextBlock; TemplatedParent for text a control
                // template generated.
                node = content.Parent ?? content.TemplatedParent;
            }
            else
            {
                // Nothing left to climb, so it cannot be inside the ancestor.
                return false;
            }
        }
        return false;
    }

    /// <summary>
    /// Click navigation for a notification: switch to its mod and surface the
    /// relevant UI (Library for updates, the translations menu for a new pack).
    /// </summary>
    private void NavigateToNotification(NotificationItem item)
    {
        // Launcher-update: not tied to a mod — open the self-update dialog directly.
        if (item.Kind == NotificationKind.LauncherUpdate)
        {
            try { LauncherUpdatePill_Click(this, new RoutedEventArgs()); }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → launcher update failed: {ex.Message}"); }
            return;
        }
        // Connectivity: informational only — nothing to navigate to.
        if (item.Kind == NotificationKind.Connectivity)
            return;

        // An announcement has nowhere in the launcher to go, so its TargetId carries a URL and
        // clicking it leaves the app. An empty one falls back to the Discord — the bell is the
        // notice, the conversation is over there. Above the profile lookup below, because there
        // is no mod attached to it.
        if (item.Kind == NotificationKind.Announcement)
        {
            if (!string.IsNullOrWhiteSpace(item.TargetId)) Services.SafeUrl.TryOpen(item.TargetId);
            else Controls.SupportLink.Open();
            return;
        }

        // New room created: open Multiplayer → Rooms (before the profile guard,
        // since a room's mod need not resolve to a catalog profile here).
        if (item.Kind == NotificationKind.RoomCreated)
        {
            try { SwitchTopTab(TopTab.Multiplayer); MultiplayerView.ShowRooms(); }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → rooms failed: {ex.Message}"); }
            return;
        }

        // An item saved while rating seasons existed (removed with rating v3): the ranking is the
        // closest thing it can still open. Before the profile guard — the ladder has no mod.
#pragma warning disable CS0618 // the value survives only so old saved notifications still load
        if (item.Kind == NotificationKind.SeasonEnded)
#pragma warning restore CS0618
        {
            try
            {
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowRanking();
            }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → ranking failed: {ex.Message}"); }
            return;
        }

        // Last month's highlights: Ranking › Highlights, on that month. Before the profile guard —
        // the ladder has no mod.
        if (item.Kind == NotificationKind.MonthlyHighlights)
        {
            // It brings the tab to the front itself, after noting what was on screen to come back to.
            try { MultiplayerView.ShowHighlightsOfLastMonth(); }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → highlights failed: {ex.Message}"); }
            return;
        }

        // Points given back (55n): the profile is where the banner waits for "Got it".
        if (item.Kind == NotificationKind.RatingRefund)
        {
            try
            {
                if (MultiplayerView.IsSignedIn) MultiplayerView.OpenProfileWindow();
                else SwitchTopTab(TopTab.Multiplayer);
            }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → refund failed: {ex.Message}"); }
            return;
        }

        // A medal: the player's own profile, on the medals of the game it was earned in. Before the
        // profile guard below: the game may have left the catalogue since, and the medal has not.
        if (item.Kind == NotificationKind.AchievementUnlocked)
        {
            try
            {
                if (MultiplayerView.IsSignedIn) MultiplayerView.ShowAchievements(item.ModId);
                else SwitchTopTab(TopTab.Multiplayer);
            }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → achievements failed: {ex.Message}"); }
            return;
        }

        // A match decided after the fact: the only place the correction is visible is the
        // player's own History. Before the profile guard for the same reason as above.
        if (item.Kind == NotificationKind.MatchRated)
        {
            try
            {
                // The window is independent of the tab now, so this no longer yanks the user
                // out of Library. Signed out there is nothing to show and no window to show
                // it in, so fall back to the tab, which is where the sign-in panel lives.
                if (MultiplayerView.IsSignedIn) MultiplayerView.ShowHistory(item.TargetId);
                else SwitchTopTab(TopTab.Multiplayer);
            }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → history failed: {ex.Message}"); }
            return;
        }

        var profile = ModRegistry.Find(item.ModId);
        if (profile == null) return;

        // New mod in the catalog, or a patch for one that is not installed: both open the
        // Workshop detail panel. Deliberately NOT the Library dashboard the update items go
        // to - there is no install here to press Update on.
        if (item.Kind == NotificationKind.NewMod
            || item.Kind == NotificationKind.ModPatchPublished)
        {
            try
            {
                SwitchTopTab(TopTab.Play);
                SelectLibraryMod(profile);
            }
            catch (Exception ex) { DiagnosticLog.Write($"Notification → new mod detail failed: {ex.Message}"); }
            return;
        }

        // Switch to the mod if it isn't already active (LoadModProfile is a
        // no-op-ish when already on it, but guard to avoid a needless reload).
        if (!string.Equals(_updateService.Profile.Id, profile.Id, StringComparison.OrdinalIgnoreCase))
            LoadModProfile(profile);

        // Bring the Library (dashboard) tab forward — it carries the PLAY /
        // UPDATE button the user wants to reach.
        SwitchTopTab(TopTab.Play);

        if (item.Kind == NotificationKind.NewTranslation)
        {
            // Open Mod Properties on the Language tab — the reliable "change
            // translation" surface (the full pack list with Apply). This replaces
            // the old attempt to force the gear ContextMenu's submenu open, which
            // did nothing because the parent menu was closed.
            try
            {
                OpenModPropertiesDialog(profile);
                _modPropertiesDialog?.ShowLanguageTab();
            }
            catch (Exception ex) { DiagnosticLog.Write($"Open translations tab failed: {ex.Message}"); }
        }
        // UpdateAvailable / UpdateFinished: landing on the Library/dashboard tab
        // above is the right target — the UPDATE / PLAY CTA lives right there.
    }

    /// <summary>
    /// Startup/refresh reconciliation for the "update finished" bell (called from
    /// ApplyCheckResult). Seeds a SILENT baseline the first time we see a version for
    /// this install; on a version ADVANCE since the last recorded value, raises the
    /// bell in the user's own session (idempotent with ApplyAsync's direct raise,
    /// which dedups on the visible list); then records the new version. Offline/
    /// degraded results are ignored.
    /// </summary>
    private void ReconcileUpdateFinishedNotification(UpdateService.CheckResult result)
    {
        if (result.Degraded || !result.IsValidInstall) return;
        var detected = result.CurrentVersion?.Ver;
        if (string.IsNullOrEmpty(detected)) return;

        var state = _config.GetState(_updateService.Profile.Id);
        var baseline = state.NotifiedInstalledVersion;
        if (string.IsNullOrEmpty(baseline))
        {
            state.NotifiedInstalledVersion = detected;     // silent baseline, no bell
            try { _config.Save(); } catch { /* best-effort */ }
            return;
        }
        if (string.Equals(baseline, detected, StringComparison.OrdinalIgnoreCase)) return;

        if (IsVersionAdvance(baseline, detected))
        {
            _notifications.RaiseUpdateFinished(
                _updateService.Profile.Id, detected,
                NoticeText.Of("NotifUpdateFinishedTitle"),
                NoticeText.Of("NotifUpdateFinishedBody",
                    _updateService.Profile.DisplayName, detected));
        }
        state.NotifiedInstalledVersion = detected;
        try { _config.Save(); } catch { /* best-effort */ }
    }

    /// <summary>
    /// True when <paramref name="to"/> is newer than <paramref name="from"/> using the
    /// shared "X.Y.Z[letter]" ordering (<see cref="LauncherUpdateService.TryParseSemVer"/>).
    /// If either doesn't parse, any change counts as an advance — better a rare wrong
    /// "finished" than silence after a real update.
    /// </summary>
    private static bool IsVersionAdvance(string from, string to)
    {
        if (LauncherUpdateService.TryParseSemVer(from, out var a)
            && LauncherUpdateService.TryParseSemVer(to, out var b))
            return b > a;
        return !string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
    }

    // Single left-click restores the window (users expect one click, like
    // Discord/Steam). Double-click still works — ShowFromTray is idempotent —
    // and right-click still opens the ContextMenu.
    private void TrayIcon_LeftClick(object sender, RoutedEventArgs e)
        => ShowFromTray();

    private void TrayIcon_DoubleClick(object sender, RoutedEventArgs e)
        => ShowFromTray();

    private void TrayMenuShow_Click(object sender, RoutedEventArgs e)
        => ShowFromTray();

    private void TrayMenuExit_Click(object sender, RoutedEventArgs e)
        => RequestHardExit();

    /// <summary>
    /// Tear the launcher down for real. Used by:
    ///   * Tray menu → Exit and brand menu → Exit (user said "stop running, even from the tray").
    ///   * ExecutePlay when CloseLauncherOnGameStart is on (game took
    ///     over, the launcher steps aside).
    ///   * The deferred exit, once a match result has been sent.
    /// Sets the bypass flag so OnClosing doesn't intercept us into the tray instead.
    ///
    /// <para><b>It CLOSES the window and never calls <c>Application.Shutdown</c> itself — that is
    /// the whole fix.</b> During Shutdown WPF raises <c>Closing</c> on every window but IGNORES its
    /// <c>Cancel</c>, so the two things OnClosing exists to do never happened for the default way
    /// to quit (the ✕ only hides to the tray): the "wait until the match result is sent" deferral
    /// let the launcher die mid-report, and answering No to "quit during a match?" quit anyway —
    /// with no kill and no /leave, i.e. the walkout the player had just declined. OnClosing's own
    /// tail calls Shutdown once the close really goes ahead, and disposes the tray icon there, so
    /// neither is done up front any more (a cancelled close must keep its icon).</para>
    ///
    /// <para>Relaunch paths (elevation, self-update, self-install) still call Shutdown directly:
    /// a new process is already waiting on the single-instance mutex, and nothing may hold it.</para>
    /// </summary>
    private void RequestHardExit()
    {
        // A second Exit while OnClosing is still deciding — its MessageBox pumps messages, so the
        // tray menu stays clickable — must not re-enter it: Close() on a closing window throws.
        if (_closingInProgress) return;
        HardExitRequested = true;
        try
        {
            Close();
        }
        catch (InvalidOperationException ex)
        {
            DiagnosticLog.Write($"MainWindow.RequestHardExit: Close() refused ({ex.Message}) — shutting down instead.");
            try { TrayIcon.Dispose(); } catch { /* best-effort */ }
            System.Windows.Application.Current.Shutdown();
            return;
        }
        // Still open: OnClosing cancelled (the result is still being sent, or the player said No).
        // Clear the flag, or the next ✕ would quit instead of hiding to the tray.
        if (!_windowClosed) HardExitRequested = false;
    }

    /// <summary>
    /// Why removing the launcher from this PC NOW would be wrong — see
    /// <see cref="SelfInstallService.UninstallBlockerFor"/> for the rule and its order.
    /// </summary>
    private string? DescribeSelfUninstallBlocker()
    {
        var multiplayer = MultiplayerView;
        var blocker = SelfInstallService.UninstallBlockerFor(
            gameRunning: _isGameRunning || multiplayer?.IsGameRunning == true,
            matchActive: multiplayer?.IsMatchActive == true || multiplayer?.IsFinishingResult == true,
            operationRunning: _isBusy && !_isCheckOnly,
            RunningAccount.Current());
        if (blocker != null) DiagnosticLog.Write($"Launcher uninstall refused for now: {blocker}");
        return blocker;
    }

    /// <summary>True while OnClosing's in-match question is on screen — see <see cref="RequestHardExit"/>.</summary>
    private bool _closingInProgress;

    /// <summary>Set once the window really closed, so RequestHardExit can tell a cancelled close.</summary>
    private bool _windowClosed;

    protected override void OnClosed(EventArgs e)
    {
        _windowClosed = true;
        base.OnClosed(e);
    }

    /// <summary>
    /// Set by the ctor when this launch seeded the ON-by-default "run in background"
    /// preference (see <see cref="StartupRegistrationService.PlanStartup"/>). Drained
    /// once by the Loaded handler, which is where the tray icon exists to hang a
    /// balloon on.
    /// </summary>
    /// <summary>
    /// Set in the constructor when this config has never been asked about auto-start.
    /// Consumed by <see cref="MaybeAskAboutBackground"/> from Loaded, because the question
    /// needs a window to sit on. Until it is answered NOTHING is written.
    /// </summary>
    private bool _askAboutBackground;

    /// <summary>
    /// Which Windows account is running the launcher, and which one is signed in. Read ONCE in
    /// the ctor: it cannot change while the process lives, and the log line that reports it has
    /// to be written before anything that depends on it (the Run-key registration, the notice).
    /// </summary>
    private readonly Services.RunningAccount.AccountInfo _account;

    /// <summary>
    /// Announce, exactly once, that the launcher now starts with Windows and lives in
    /// the tray. Auto-start is ON by default — this balloon is what keeps that default
    /// from being SILENT, which is the part of the old opt-in rule worth keeping: the
    /// user is told what changed and where to undo it. Bypasses the
    /// <c>ShowToastNotifications</c> gate for the same reason
    /// <see cref="MaybeShowClosedToTrayHint"/> does — it's one-time onboarding, not an
    /// operational toast.
    /// </summary>
    /// <summary>
    /// Put the auto-start question, once, and carry out the answer.
    ///
    /// <para>Returns true when it asked — the caller uses that to keep the first launch to
    /// ONE dialog, which is the same courtesy the seed balloon used to get.</para>
    ///
    /// <para>A launch with no window cannot ask, so it is skipped: that case can only be a
    /// <c>--minimized</c> logon launch, which implies a Run key, which implies the question
    /// was already answered. The guard is there for the impossible case rather than the
    /// expected one, because the alternative is a dialog nobody can see.</para>
    /// </summary>
    private bool MaybeAskAboutBackground()
    {
        if (!_askAboutBackground) return false;
        _askAboutBackground = false;
        if (App.StartMinimized)
        {
            DiagnosticLog.Write("Run in background: started hidden, so the question waits.");
            return false;
        }

        // Only the Yes button sets DialogResult; the X, Escape and a closed window all land
        // here as false. Consent is never inferred from a dismissal.
        bool accepted = new BackgroundConsentDialog { Owner = this }.ShowDialog() == true;
        DiagnosticLog.Write($"Run in background: the user answered {(accepted ? "yes" : "no")}.");
        ExecuteStartupPlan(StartupRegistrationService.PlanAnswer(accepted));
        return true;
    }

    /// <summary>
    /// Write down an answer and make the registry agree with it.
    ///
    /// <para>Marker FIRST, exactly as the old seed did and for the same reason: a failed
    /// registry write (managed-PC policy, AV) must not leave the question re-asking on every
    /// launch. The three flags are set TOGETHER — they are one choice with one switch in
    /// Settings, and a config where they disagree is the silent divergence this whole area
    /// was built to avoid.</para>
    ///
    /// <para>The Run key targets the STABLE installed copy when one exists, not the volatile
    /// running exe — otherwise launching a portable/dev build would heal the key onto a path
    /// (publish\, bin\Debug\, a moved download) that can be gone by the next login, which is
    /// exactly how auto-start silently did nothing. ResolveAutoStartExe falls back to the
    /// running exe when there is no canonical copy, so a not-installed portable user is
    /// unchanged. It never auto-installs; that stays opt-in.</para>
    /// </summary>
    private void ExecuteStartupPlan(StartupRegistrationService.BackgroundStartupPlan plan)
    {
        if (plan.SeedNow)
        {
            _config.BackgroundDefaultSeeded = true;
            _config.StartWithWindows = plan.Register;
            _config.MinimizeToTray = plan.Register;
            _config.StartMinimized = plan.Register;
            DiagnosticLog.Write(
                $"Run in background: recording the answer (register={plan.Register}). " +
                "One-time per config; it is honoured literally from here on.");
            try { _config.Save(); }
            catch (Exception ex) { DiagnosticLog.Write($"Background answer: config save failed: {ex.Message}"); }
        }

        StartupRegistrationService.Apply(
            plan.Register,
            startMinimized: _config.StartMinimized,
            exePathOverride: Services.SelfInstallService.ResolveAutoStartExe());
    }

    /// <summary>
    /// Announce, exactly once, that the launcher switched Age of Empires III's game recording on.
    /// Recording is enabled by default because a match with no recording has no result — but a
    /// default that edits a file in the player's Documents folder must never be silent.
    ///
    /// <para><b>Why the flag is persisted rather than a field.</b> The write happens inside
    /// <see cref="Services.GameLauncher"/> at the instant the player leaves for the game: there is
    /// no window to put a message on, and a balloon raised then would land behind a full-screen
    /// game. So the notice waits for the next moment the launcher is actually on screen, and has
    /// to survive the launcher being closed in between.</para>
    ///
    /// <para><b>Returns without clearing the flag while the game is running</b> — the notice is
    /// owed to the player either way, and clearing it here would spend it on a balloon nobody can
    /// see. Bypasses the <c>ShowToastNotifications</c> gate like the other one-time onboarding
    /// notices; this is not an operational toast.</para>
    /// </summary>
    private void MaybeShowGameRecordingNotice()
    {
        if (!_config.GameRecordingNoticePending) return;
        if (_isGameRunning) return;

        _config.GameRecordingNoticePending = false;
        _config.GameRecordingNoticeShown = true;
        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"Game recording notice flag save failed: {ex.Message}"); }

        try
        {
            TrayIcon.ShowBalloonTip(
                WarsOfLibertyLauncher.Localization.Strings.Get("TrayGameRecordingTitle"),
                WarsOfLibertyLauncher.Localization.Strings.Get("TrayGameRecordingBody"),
                Hardcodet.Wpf.TaskbarNotification.BalloonIcon.Info);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Game recording balloon failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Resolve the UI language at startup and apply it. "Follow the Windows display
    /// language until the user overrides it in Settings": while
    /// <see cref="LauncherConfig.LanguageExplicitlyChosen"/> is false (a fresh config,
    /// or any config predating that flag) the language is re-derived from
    /// <see cref="System.Globalization.CultureInfo.CurrentUICulture"/> each launch, so
    /// a Spanish Windows shows Spanish without the player touching anything. Once they
    /// pick a language in Settings the flag is set and this leaves it alone. The OS
    /// culture is logged so a "still English" report is diagnosable.
    /// </summary>
    private void ApplyStartupLanguage()
    {
        try
        {
            if (!_config.LanguageExplicitlyChosen)
            {
                var osLang = LauncherConfig.DefaultLanguageForCulture(
                    System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
                DiagnosticLog.Write(
                    $"Startup language: following OS — CurrentUICulture={System.Globalization.CultureInfo.CurrentUICulture.Name} → {osLang} (was {_config.Language}).");
                if (!string.Equals(_config.Language, osLang, StringComparison.Ordinal))
                {
                    _config.Language = osLang;
                    try { _config.Save(); }
                    catch (Exception ex) { DiagnosticLog.Write($"Startup language save failed: {ex.Message}"); }
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ApplyStartupLanguage failed: {ex.Message}");
        }
        Strings.SetLanguage(_config.Language);
    }

    /// <summary>
    /// Explains, once, that the launcher is running under a different Windows account than the
    /// one signed in — so this player's recorded games, saves, home city decks and launcher
    /// settings are being written into that account's folders rather than their own, and end up
    /// split between the two the moment they also open the launcher normally.
    ///
    /// <para>Informational only. The launcher cannot merge the folders: the game inherits the
    /// account the launcher runs as, and putting it back would mean launching it under a
    /// borrowed token — the pattern antivirus heuristics punish, which this project has always
    /// refused. See <see cref="Services.RunningAccount"/> for the measured case.</para>
    ///
    /// <para>Shown exactly once (<see cref="LauncherConfig.CrossUserAccountNoticeShown"/>, set
    /// BEFORE the dialog so a dismissal or a crash can't re-nag), and never on a
    /// <c>--minimized</c> tray launch, where a modal over a hidden window is the opposite of
    /// useful. Because each account has its own config, it appears once in the config of the
    /// account that has the problem — which is the one it is about.</para>
    ///
    /// Returns true when the dialog was shown, so the caller can keep this launch to a single
    /// onboarding popup.
    /// </summary>
    private bool MaybeWarnAboutAccountMismatch()
    {
        if (!_account.Mismatch) return false;
        if (App.StartMinimized) return false;
        if (_config.CrossUserAccountNoticeShown) return false;

        // Marker FIRST — one notice per config, even if the dialog fails to open or this launch
        // is killed while it is up.
        _config.CrossUserAccountNoticeShown = true;
        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"Cross-user notice: config save failed: {ex.Message}"); }

        // Where the data is going now: the active mod's own folder when we know it, since that is
        // the one the player would go looking for. Falling back to Documents keeps the dialog
        // truthful for a mod that declares none rather than leaving the box blank.
        var folderName = UserDataService.ResolveFolderName(_updateService.Profile, _config);
        var current = (string.IsNullOrEmpty(folderName) ? null : UserDataService.GetUserDataFolder(folderName))
            ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        DiagnosticLog.Write(
            $"Cross-user notice: showing it once (process='{_account.ProcessUser}' " +
            $"session='{_account.SessionUser}', data at '{current}').");

        CrossUserAccountDialog.ShowNotice(
            this, _account, current,
            Services.RunningAccount.SignedInDataFolder(_account.SessionUser, folderName));
        return true;
    }

    /// <summary>
    /// First-launch offer to make auto-start DURABLE by installing a stable copy
    /// on this PC. Auto-start (default-ON) registers whatever exe is running; a
    /// portable exe that the player later moves/deletes silently breaks the Run
    /// key (the exact bug the maintainer hit with <c>publish\</c>). So the first
    /// time we're running a portable build with auto-start on, offer the same
    /// "Install on this PC" the Settings button does — copy to the canonical
    /// <c>%LocalAppData%\Programs</c> location (no admin) and re-point auto-start
    /// there for good.
    ///
    /// Opt-in (an explicit Yes), so it respects <see cref="Services.SelfInstallService"/>'s
    /// "nothing installs itself" contract, and shown exactly ONCE
    /// (<see cref="LauncherConfig.SelfInstallPromptShown"/>, set BEFORE the attempt
    /// so a failure/decline can't re-nag). Gated so it only fires when it can
    /// actually help: a visible (manual) launch — never a <c>--minimized</c>
    /// tray launch — with auto-start on and no runnable canonical copy yet. If one
    /// already exists (the maintainer, or a returning installed user), auto-start
    /// is already durable and this stays silent.
    ///
    /// Returns true when the dialog was shown, so the caller can suppress the seed
    /// balloon and keep first-launch onboarding to a single popup. On a successful
    /// install the process relaunches from the canonical copy and exits, so the
    /// return value only matters on the decline / failed paths.
    /// </summary>
    private bool MaybeOfferSelfInstall()
    {
        if (App.StartMinimized) return false;
        if (!_config.StartWithWindows) return false;
        if (_config.SelfInstallPromptShown) return false;
        if (Services.SelfInstallService.CanonicalLooksRunnable()) return false;

        // Mark it shown FIRST — one offer per config, even if the install fails or
        // the user declines or this launch is killed mid-dialog.
        _config.SelfInstallPromptShown = true;
        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"SelfInstall offer: config save failed: {ex.Message}"); }

        // Themed dialog (not the white OS MessageBox) so the first thing a player
        // sees matches the launcher's look. By now the first-run language chooser
        // has already set the UI language, so it shows localized.
        var accepted = new SelfInstallPromptDialog { Owner = this }.ShowDialog() == true;
        if (!accepted)
            return true; // stay portable (auto-start keeps pointing at this exe)

        var (ok, msg) = Services.SelfInstallService.Install();
        if (!ok)
        {
            DiagnosticLog.Write($"First-launch self-install failed: {msg}");
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgSettingsBgInstallPromptTitle"),
                Strings.Get("DlgSettingsBgInstallFailed"),
                ConfirmTone.Caution);
            return true; // stay portable
        }

        // Installed. Relaunch from the canonical copy (hard-exits this portable
        // instance); the relaunched instance self-heals the Run key to the
        // canonical exe via its ctor Apply(ResolveAutoStartExe()).
        Services.SelfInstallService.RelaunchInstalledAndExit();
        return true;
    }

    /// <summary>
    /// The first time the launcher hides to the tray on close, show a single
    /// balloon so the user knows it's still running there (and how to fully
    /// quit) instead of thinking the app crashed/vanished. Fires exactly once
    /// — guarded by <see cref="LauncherConfig.ClosedToTrayHintShown"/> — and
    /// bypasses the <c>ShowToastNotifications</c> gate on purpose: this is
    /// one-time onboarding, not an operational toast. Called from OnClosing
    /// right after <see cref="HideToTray"/> (so the icon is already visible).
    /// </summary>
    private void MaybeShowClosedToTrayHint()
    {
        if (_config.ClosedToTrayHintShown) return;
        _config.ClosedToTrayHintShown = true;
        try { _config.Save(); }
        catch (Exception ex) { DiagnosticLog.Write($"Save close-to-tray hint flag failed: {ex.Message}"); }

        try
        {
            TrayIcon.ShowBalloonTip(
                WarsOfLibertyLauncher.Localization.Strings.Get("TrayClosedHintTitle"),
                WarsOfLibertyLauncher.Localization.Strings.Get("TrayClosedHintBody"),
                Hardcodet.Wpf.TaskbarNotification.BalloonIcon.Info);
        }
        catch (Exception ex)
        {
            // Balloons can be policy-disabled on locked-down systems; the
            // tray icon + its Exit menu still work, so this is non-fatal.
            DiagnosticLog.Write($"Close-to-tray hint balloon failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Mod-specific UI refresh: only the bits that actually differ between
    /// profiles (window title, banner, accent-tinted PLAY button, banner
    /// image, tab/top-tab underlines that use the accent). Mod switches
    /// call this directly to skip the full ApplyLanguage cost (~40
    /// control updates and a tray-label rebuild) on what should feel
    /// like an instant tile click. ApplyLanguage calls it too as its
    /// first step, so a language change keeps the same surface.
    /// </summary>
    private void RefreshActiveModUi()
    {
        var profile = _updateService.Profile;
        Title = Strings.Format("WindowTitle", profile.DisplayName);
        ActiveModBanner.Title = profile.DisplayName.ToUpperInvariant();

        var subtitle = string.IsNullOrWhiteSpace(profile.Subtitle)
            ? Strings.Get("Subtitle")
            : profile.Subtitle;
        if (ElevationService.IsRunningAsAdmin())
            subtitle += "  " + Strings.Get("StatusRunningAsAdmin");
        ActiveModBanner.Subtitle = subtitle;

        try { ActionPanelControl.PlayButton.Background = Brush(profile.AccentColor); }
        catch { /* bad hex in a profile — keep the XAML default */ }

        RefreshActiveModBanner();
        RefreshTabsHighlight();
        RefreshTopTabHighlight();
    }

    /// <summary>Refresh every translatable string in the UI from the table.</summary>
    private void ApplyLanguage()
    {
        if (_pendingLauncherUpdate != null) ApplyLauncherUpdatePillText(_pendingLauncherUpdate);
        ApplyLibraryStrings();
        ScheduleLibraryRefresh();
        // Mod-dependent UI (window title, banner, accent-tinted PLAY button,
        // banner image) factored out so mod-switch can call just that
        // without paying the cost of re-localising every label in the
        // window. The split keeps ApplyLanguage as the single source of
        // truth for language changes — full re-localisation still touches
        // both halves here.
        RefreshActiveModUi();
        // Sidebar text (status box, actions, game footer, tabs)
        ModsBarLabel.Text = Strings.Get("ModsBarLabel");
        // SetAccountChip writes it only when the session changes, so a language switch
        // while signed out left "Iniciar sesión" beside an English nav bar.
        SignInChip.Content = Strings.Get("NavSignIn");
        ActionPanelControl.ActionsLabel.Text = Strings.Get("ActionsLabel");
        if (DashboardCopyChip != null)
            DashboardCopyChip.ToolTip = Strings.Get("DashboardActiveCopyTooltip");

        // Localized hover tooltips for the dashboard's mod buttons (these were
        // previously hardcoded English or had none). The primary CTA tooltip is
        // dynamic (set per-state in SetPrimaryAction). Set here so they follow the
        // language switch. Null-guarded because ApplyLanguage can run early.
        if (DashboardSettingsButton != null)
            DashboardSettingsButton.ToolTip = TooltipHelper.Wrap(Strings.Get("TipGearButton"));
        if (DashboardChangeModButton != null)
            DashboardChangeModButton.ToolTip = TooltipHelper.Wrap(Strings.Get("TipChangeMod"));
        if (DashboardSearchInstallButton != null)
            DashboardSearchInstallButton.ToolTip = TooltipHelper.Wrap(Strings.Get("TipSearchInstall"));
        if (DashboardPauseButton != null)
            DashboardPauseButton.ToolTip = TooltipHelper.Wrap(Strings.Get("TipPauseResume"));
        if (DashboardCancelButton != null)
            DashboardCancelButton.ToolTip = TooltipHelper.Wrap(Strings.Get("TipCancel"));
        // The progress strip's column captions. They were written into MainWindow.xaml as
        // Spanish literals on TextBlocks with NO x:Name, which is worse than a missing
        // translation: with no name there is no generated field, so nothing COULD reach
        // them and an English launcher showed VELOCIDAD / TIEMPO RESTANTE / PROGRESO under
        // English text. The values beneath them were always fine — they come from the
        // legacy panel, which goes through Strings.
        if (DashboardProgressSpeedLabel != null)
            DashboardProgressSpeedLabel.Text = Strings.Get("ProgressColSpeed");
        if (DashboardProgressEtaLabel != null)
            DashboardProgressEtaLabel.Text = Strings.Get("ProgressColRemaining");
        if (DashboardProgressPercentLabel != null)
            DashboardProgressPercentLabel.Text = Strings.Get("ProgressColPercent");
        // Names the menu the click opens, not one of its items — "Profile" would be a
        // promise the click does not keep, since what appears is a menu.
        if (AccountButton != null)
            AccountButton.ToolTip = TooltipHelper.Wrap(Strings.Get("MpAccountMenuTooltip"));
        if (ConnectionChip != null)
            ConnectionChip.ToolTip = TooltipHelper.Wrap(Strings.Get("MpChipMenuTooltip"));
        // The "INSTALLED VERSION / LATEST AVAILABLE" labels lived in the
        // top-of-sidebar status box that was removed; the ProgressPanel
        // at the bottom now covers the same info via RefreshIdlePanel.
        MainTabsControl.NewsPlaceholderText.Text = Strings.Get("NewsPlaceholder");

        // Sidebar nav labels (Redesign 2 — vertical sidebar). The Buttons
        // keep their old TopTab* x:Names so SwitchTopTab() and
        // RefreshTopTabHighlight() don't need to change, but the actual
        // visible label now lives in an inner TextBlock (SidebarLabel*)
        // because each button hosts an icon+label StackPanel as Content.
        SidebarLabelDashboard.Text = Strings.Get("TopTabPlay");
        SidebarLabelCatalog.Text = Strings.Get("TopTabMods");
        SidebarLabelMultiplayer.Text = Strings.Get("TopTabMultiplayer");
        // (SidebarLabelSettings / SidebarLabelSupport / SidebarLabelWiki
        // no longer exist in MainWindow.xaml — Support+Wiki were
        // collapsed into a single SETTINGS row, then SETTINGS itself
        // got pulled out of the sidebar and into the brand menu
        // (click "AOE3 LAUNCHER" wordmark). The orphan handlers and
        // string keys live on as dead code in case we want to revive
        // any of them.)

        // v1.0 multiplayer tab — propagate language changes into the
        // UserControl's own string cache. Layout strings (subtabs, sign-in
        // gate copy) are owned by the control itself.
        MultiplayerView.RefreshStrings();
        SettingsTeaserText.Text = Strings.Get("SettingsTabTeaser");
        OpenSettingsTabButton.Content = Strings.Get("SettingsTabOpen");

        // v0.9 mods browser: header strings + filter labels + empty-state.
        // Cards are (re)rendered by RefreshModsBrowser whenever ModRegistry
        // or the active mod changes; ApplyLanguage only updates static
        // chrome.
        // Header chrome.
        ModsBrowserView.HeaderTitleText = Strings.Get("ModsBrowserHeaderTitle");
        ModsBrowserView.HeaderSubtitleText = Strings.Get("ModsBrowserHeaderSubtitle");
        ModsBrowserView.EmptyMessage = Strings.Get("ModsBrowserEmpty");
        ModsBrowserView.DetailEmptyMessage = Strings.Get("ModsBrowserDetailEmpty");
        ModsBrowserView.SearchPlaceholder = Strings.Get("ModsBrowserSearchPlaceholder");
        ModsBrowserView.ListSummaryFormat = Strings.Get("ModsBrowserListSummary");

        // Header action buttons.
        ModsBrowserView.RefreshCatalogLabel = Strings.Get("ModsBrowserRefreshCatalog");
        ModsBrowserView.RefreshCatalogTooltip = Strings.Get("TipWsRefreshCatalog");
        ModsBrowserView.PublishModLabel = Strings.Get("ModsBrowserMenuPublish");
        ModsBrowserView.PublishModTooltip = Strings.Get("TipWsPublish");
        ModsBrowserView.SubTabMyModsLabel = Strings.Get("ModsBrowserSubTabMyMods");
        ModsBrowserView.SubTabMyModsTooltip = Strings.Get("TipWsSubTabMyMods");
        ModsBrowserView.SubTabCatalogLabel = Strings.Get("ModsBrowserSubTabCatalog");
        ModsBrowserView.SubTabCatalogTooltip = Strings.Get("TipWsSubTabCatalog");

        // Filter chips + sort dropdown.
        ModsBrowserView.FiltersLabelText = Strings.Get("ModsBrowserFiltersLabel");
        ModsBrowserView.SortLabelText = Strings.Get("ModsBrowserSortLabel");
        ModsBrowserView.SetFilterLabels(
            Strings.Get("ModsBrowserFilterAll"),
            Strings.Get("ModsBrowserFilterInstalled"),
            Strings.Get("ModsBrowserFilterNotInstalled"),
            Strings.Get("ModsBrowserFilterUpdates"),
            Strings.Get("ModsBrowserFilterCompatible"));
        ModsBrowserView.SetFilterTooltips(
            Strings.Get("TipWsFilterAll"),
            Strings.Get("TipWsFilterInstalled"),
            Strings.Get("TipWsFilterNotInstalled"),
            Strings.Get("TipWsFilterUpdates"),
            Strings.Get("TipWsFilterCompatible"));
        ModsBrowserView.SetSortItems(
            Strings.Get("ModsBrowserSortRecent"),
            Strings.Get("ModsBrowserSortName"),
            Strings.Get("ModsBrowserSortStatus"));

        // Status badge labels.
        ModsBrowserView.BadgeNotInstalled = Strings.Get("ModsBrowserBadgeNotInstalled");
        ModsBrowserView.BadgeInstalled = Strings.Get("ModsBrowserBadgeInstalled");
        ModsBrowserView.BadgeUpdateAvailable = Strings.Get("ModsBrowserBadgeUpdate");
        ModsBrowserView.BadgeIncompatible = Strings.Get("ModsBrowserBadgeIncompatible");
        ModsBrowserView.BadgeError = Strings.Get("ModsBrowserBadgeError");
        ModsBrowserView.BadgeBaseGameLabel = Strings.Get("ModsBrowserBadgeBase");

        // Detail panel labels.
        ModsBrowserView.DetailDeveloperLabel = Strings.Get("ModsBrowserDetailDeveloper");
        ModsBrowserView.DetailVersionLabel = Strings.Get("ModsBrowserDetailVersion");
        ModsBrowserView.DetailAvailableVersionLabel = Strings.Get("ModsBrowserDetailAvailable");
        ModsBrowserView.DetailInstallTypeLabel = Strings.Get("ModsBrowserDetailInstallType");
        ModsBrowserView.DetailUpdateMechLabel = Strings.Get("ModsBrowserDetailUpdates");
        ModsBrowserView.DetailLanguagesLabel = Strings.Get("ModsBrowserDetailLanguages");
        ModsBrowserView.DetailMetaTitleText = Strings.Get("ModsBrowserDetailMetaTitle");
        ModsBrowserView.InstallTypeIsolatedText = Strings.Get("ModsBrowserInstallTypeIsolated");
        ModsBrowserView.InstallTypeOverlayText = Strings.Get("ModsBrowserInstallTypeOverlay");
        ModsBrowserView.UpdateMechAutomaticText = Strings.Get("ModsBrowserUpdateMechAutomatic");
        ModsBrowserView.UpdateMechExternalText = Strings.Get("ModsBrowserUpdateMechExternal");
        ModsBrowserView.UpdateMechManualText = Strings.Get("ModsBrowserUpdateMechManual");
        ModsBrowserView.GalleryTitleText = Strings.Get("WorkshopGalleryTitle");
        ModsBrowserView.DetailLinksTitleText = Strings.Get("ModsBrowserDetailLinks");
        ModsBrowserView.LinkTypeWebsiteLabel = Strings.Get("ModLinkTypeWebsite");
        ModsBrowserView.LinkTypeDiscordLabel = Strings.Get("ModLinkTypeDiscord");
        ModsBrowserView.LinkTypeModDbLabel = Strings.Get("ModLinkTypeModDb");
        ModsBrowserView.LinkTypeForumLabel = Strings.Get("ModLinkTypeForum");
        ModsBrowserView.LinkTypeWikiLabel = Strings.Get("ModLinkTypeWiki");
        ModsBrowserView.LinkTypeVideoLabel = Strings.Get("ModLinkTypeVideo");
        ModsBrowserView.LinkTypeOtherLabel = Strings.Get("ModLinkTypeOther");
        ModsBrowserView.DetailInstallLabel = Strings.Get("ModsBrowserActionInstall");
        ModsBrowserView.DetailUpdateLabel = Strings.Get("ModsBrowserActionUpdate");
        ModsBrowserView.DetailPlayLabel = Strings.Get("ModsBrowserActionPlay");
        ModsBrowserView.DetailRepairLabel = Strings.Get("ModsBrowserActionRepair");
        ModsBrowserView.DetailIncompatibleLabel = Strings.Get("ModsBrowserActionIncompatible");
        ModsBrowserView.DetailSwitchActiveLabel = Strings.Get("ModsBrowserActionSwitchActive");
        ModsBrowserView.DetailUninstallLabel = Strings.Get("ModsBrowserActionUninstall");
        // Workshop redesign: per-row Add/Remove + Built-in labels.
        ModsBrowserView.BtnAddToCollectionLabel = Strings.Get("ModsBrowserBtnAdd");
        ModsBrowserView.BtnRemoveFromCollectionLabel = Strings.Get("ModsBrowserBtnRemove");
        ModsBrowserView.BtnBuiltinLabel = Strings.Get("ModsBrowserBtnBuiltin");
        ModsBrowserView.BtnInCollectionLabel = Strings.Get("ModsBrowserInCollection");
        ModsBrowserView.BtnOpenInLibraryLabel = Strings.Get("ModsBrowserBtnOpenInLibrary");
        ModsBrowserView.LocalModBadgeLabel = Strings.Get("ModsBrowserLocalBadge");
        ModsBrowserView.RemoveLocalModLabel = Strings.Get("ModsBrowserRemoveLocal");
        ModsBrowserView.BadgeTooltipText = Strings.Get("ModsBrowserBadgeTooltip");

        // Header ⋯ menu is empty now — publish was promoted to its own
        // accent-outlined header button (PublishModButton), so the overflow
        // hides itself. SetMoreMenuItems stays wired for future secondary
        // actions; passing no items collapses the ⋮ button.
        ModsBrowserView.SetMoreMenuItems();

        RefreshModsBrowser();

        RefreshTopTabHighlight();
        ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("ProgressCurrentPatch");
        ProgressPanelControl.LblOverall.Text = Strings.Get("ProgressOverall");
        RepaintProgressEndLabels();
        // Sidebar buttons. Each one's Content is a Grid/StackPanel with an
        // icon + a named TextBlock — we update only the TextBlock so the
        // icon survives a language change. Verify/Repair/Uninstall live
        // in the gear menu now and aren't rebound here.
        ActionPanelControl.StopButton.Content = Strings.Get("BtnStop");
        ActionPanelControl.UpdateButtonText.Text = Strings.Get("BtnUpdate");
        ActionPanelControl.MoreButtonText.Text = Strings.Get("BtnConfig");
        ActionPanelControl.OpenFolderButtonText.Text = Strings.Get("BtnOpenFolder");
        // (LauncherSettingsButtonText label retranslation removed — the
        // gear-cog button in the hero corner was retired; the brand-menu
        // entry that replaces it pulls its label from Strings on every
        // popup build, so no per-language UI pump is needed here.)
        // Tray labels follow the launcher language. Safe to call even
        // when the tray icon is hidden; ContextMenu lives on the XAML
        // element regardless of Visibility.
        RefreshTrayLabels();
        RefreshNotificationLabels();
        RefreshNotificationBadge();
        // Re-paint the primary button under the new locale: SetPrimaryAction
        // pulls each label from Strings, so calling it with the current
        // action key picks up the translated text.
        SetPrimaryAction(_primaryAction);
        // Tab labels (right-pane tabs)
        MainTabsControl.TabNoticias.Content = Strings.Get("TabNoticias");
        MainTabsControl.TabChangelog.Content = Strings.Get("TabChangelog");
        MainTabsControl.TabAyuda.Content = Strings.Get("TabAyuda");
        RefreshTabsHighlight();
        // Game footer + banner background tied to the active profile
        RefreshActiveModBanner();
        RefreshIdlePanel();
        // Headers (the visible label of each item)
        ActionPanelControl.UninstallMenuItem.Header = Strings.Get("MenuUninstall");
        ActionPanelControl.MenuFolders.Header = Strings.Get("MenuManagePaths");
        ActionPanelControl.MenuOpenAoE3Folder.Header = Strings.Get("MenuOpenAoE3Folder");
        ActionPanelControl.MenuSelectModFolder.Header = Strings.Format(
            "MenuSelectModFolder", _updateService.Profile.DisplayName);
        ActionPanelControl.MenuSelectAoE3Folder.Header = Strings.Get("MenuSelectAoE3Folder");
        ActionPanelControl.MenuUserData.Header = Strings.Get("MenuUserData");
        ActionPanelControl.MenuOpenUserDataFolder.Header = Strings.Get("MenuOpenUserDataFolder");
        ActionPanelControl.MenuCreateBackupNow.Header = Strings.Get("MenuCreateBackupNow");
        ActionPanelControl.MenuRestoreUserData.Header = Strings.Get("MenuRestoreUserData");
        ActionPanelControl.MenuCheckForUpdates.Header = Strings.Get("MenuCheckForUpdates");
        ActionPanelControl.MenuGameLanguage.Header = Strings.Get("MenuGameLanguage");
        ActionPanelControl.MenuRepairInstall.Header = Strings.Get("MenuRepairInstall");
        ActionPanelControl.MenuInstallAnotherCopy.Header = Strings.Get("MenuInstallAnotherCopy");
        ActionPanelControl.MenuVerifyFiles.Header = Strings.Get("MenuVerifyFiles");
        ActionPanelControl.MenuViewLogs.Header = Strings.Get("MenuViewLogs");

        // Section headers — small-caps gray labels grouping items in the
        // Settings menu. Not clickable; just visual organization.
        ActionPanelControl.MenuSectionPaths.Header = Strings.Get("MenuSectionPaths");
        ActionPanelControl.MenuSectionUserData.Header = Strings.Get("MenuSectionUserData");
        ActionPanelControl.MenuSectionLanguage.Header = Strings.Get("MenuSectionLanguage");
        ActionPanelControl.MenuSectionMaintenance.Header = Strings.Get("MenuSectionMaintenance");
        ActionPanelControl.MenuSectionAdvanced.Header = Strings.Get("MenuSectionAdvanced");
        ActionPanelControl.MenuSectionDanger.Header = Strings.Get("MenuSectionDanger");

        // Tooltips on LEAF items only — items with submenus (Carpetas,
        // Datos de usuario) are self-explanatory once the submenu opens,
        // and showing a tooltip on top of the submenu just causes visual
        // conflict. Same pattern as VS Code, Notion, native OS menus.
        ActionPanelControl.MoreButton.ToolTip = BuildMenuTooltip(
            Strings.Get("TooltipSettings"), Strings.Get("TooltipSettingsBody"));
        ActionPanelControl.MenuOpenAoE3Folder.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuOpenAoE3Folder.Header, Strings.Get("TooltipMenuOpenAoE3Folder"));
        ActionPanelControl.MenuSelectModFolder.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuSelectModFolder.Header,
            Strings.Format("TooltipMenuSelectModFolder", _updateService.Profile.DisplayName));
        ActionPanelControl.MenuSelectAoE3Folder.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuSelectAoE3Folder.Header, Strings.Get("TooltipMenuSelectAoE3Folder"));
        ActionPanelControl.MenuOpenUserDataFolder.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuOpenUserDataFolder.Header, Strings.Get("TooltipMenuOpenUserDataFolder"));
        ActionPanelControl.MenuCreateBackupNow.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuCreateBackupNow.Header, Strings.Get("TooltipMenuCreateBackupNow"));
        ActionPanelControl.MenuRestoreUserData.ToolTip = BuildMenuTooltip(
            Strings.Get("MenuRestoreUserData"), Strings.Get("TooltipMenuRestoreUserData"));
        ActionPanelControl.MenuCheckForUpdates.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuCheckForUpdates.Header, Strings.Get("TooltipMenuCheckForUpdates"));
        ActionPanelControl.MenuRepairInstall.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuRepairInstall.Header, Strings.Get("TooltipMenuRepairInstall"));
        ActionPanelControl.MenuVerifyFiles.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuVerifyFiles.Header, Strings.Get("TooltipMenuVerifyFiles"));
        ActionPanelControl.MenuInstallAnotherCopy.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuInstallAnotherCopy.Header, Strings.Get("TooltipMenuInstallAnotherCopy"));
        ActionPanelControl.MenuViewLogs.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.MenuViewLogs.Header, Strings.Get("TooltipMenuViewLogs"));
        ActionPanelControl.UninstallMenuItem.ToolTip = BuildMenuTooltip(
            (string)ActionPanelControl.UninstallMenuItem.Header, Strings.Get("TooltipMenuUninstall"));

        // The UpdateButton's label is fixed at "Update" — its visibility (not
        // its label) is what tracks state: it only shows when the active mod
        // is detected with a known version AND has pending patches. The old
        // multi-purpose flow that switched the label between Install / Update
        // / Check is gone; the unified primary button (PlayButton) covers
        // Install, and Check lives in the gear menu.

        // (EN/ES toggle highlight removed — the inline language toggles
        // were retired from the hero corner. Users now pick the
        // launcher language from LauncherSettingsDialog's LanguageCombo,
        // which doesn't need an external "active state" highlight
        // because the combo itself shows the current selection.)
    }

    // ------------------------------------------------------------------------
    // Folder browse
    // ------------------------------------------------------------------------

    private async void BrowseAoE3Button_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Strings.Get("DlgAoE3FolderPickerTitle"),
            Multiselect = false
        };

        // Pre-fill with a sensible starting directory
        if (!string.IsNullOrEmpty(_config.GameExecutable)
            && Directory.Exists(Path.GetDirectoryName(_config.GameExecutable)))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_config.GameExecutable)!;
        }

        if (dialog.ShowDialog(this) != true) return;

        // TrimEndingDirectorySeparator keeps a root whole: a picked "D:\" must stay "D:\", never
        // the bare "D:", which is drive-RELATIVE wherever it is used as a folder on its own
        // (GetFullPath, Directory.Exists, a saved path). Path.Combine("D:", x) is "D:\x" on .NET.
        var chosen = Path.TrimEndingDirectorySeparator(dialog.FolderName);

        // Try to find age3y.exe in the selected folder or its bin\ subfolder
        string? resolvedExe = null;
        var candidates = new[]
        {
            Path.Combine(chosen, "age3y.exe"),
            Path.Combine(chosen, "bin", "age3y.exe"),
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                resolvedExe = candidate;
                break;
            }
        }

        if (resolvedExe == null)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgInvalidAoE3FolderTitle"),
                Strings.Get("DlgInvalidAoE3FolderBody"),
                ConfirmTone.Caution);
            return;
        }

        // Save and update UI
        _config.GameExecutable = resolvedExe;
        // Persist the AoE3 base folder DURABLY too (survives mod switches, which
        // clear GameExecutable). This is what makes a non-standard, manually-
        // pointed AoE3 — including the detect-only stock aoe3-tad profile — stay
        // recognized. Derive the data\-containing root from the picked exe.
        var aoe3Root = GameLauncher.DeriveAoe3RootFromExe(resolvedExe, Directory.Exists);
        if (!string.IsNullOrEmpty(aoe3Root))
            _config.Aoe3ManualPath = aoe3Root;
        // Manual path picker invalidates the cached AoE3 detection — the
        // next StatusCard refresh re-scans so the badge flips from
        // "AoE3 not found" to ready immediately.
        InvalidateAoe3DetectedCache();
        // The base-game profile's cached check is the one result that depends on
        // WHERE AoE3 is — and it is usually a cached "not installed", the very thing
        // the user is fixing. Left in place, it was replayed on every visit until
        // the launcher restarted: a player picked his folder three times and saw
        // nothing change. Every stock profile, not only the active one: the pick
        // can be made from another mod's page.
        foreach (var stock in ModRegistry.All.Where(p => p.IsStockGame))
            ForgetCheckResult(stock.Id);
        _config.Save();
        DiagnosticLog.Write($"User manually set AoE3 path: {resolvedExe} (root='{aoe3Root ?? "(none)"}')");

        RefreshIdlePanel();
        // Keep an open Mod Properties window in sync with the new AoE3 path.
        _modPropertiesDialog?.RefreshData();
        SetStatus(Strings.Get("StatusAoE3Configured"));

        if (!_updateService.Profile.IsStockGame) return;
        try
        {
            // No forceInstallPath: the stock branch resolves through
            // GameLauncher.FindAoe3InstallRoot, which already reads the path saved above.
            await CheckAsync();
            _modPropertiesDialog?.RefreshData();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Re-check after the AoE3 folder pick failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Drives the StatusCard at the top of the sidebar (the three labelled
    /// rows: state badge, installed version, latest version, plus the
    /// optional "AoE3 missing" row). The progress panel below has its own
    /// idle look (<see cref="RefreshIdleProgressPanel"/>) — this one is
    /// purely about the mod's status.
    /// </summary>
    /// <summary>
    /// Cached AoE3-detected check. <see cref="GameLauncher.FindAoe3Install"/>
    /// does a multi-drive + Steam VDF + GOG registry + retail registry scan
    /// that's 50-150ms on a machine where AoE3 isn't installed. AoE3 install
    /// state is stable for the launcher's lifetime so we memoise the result
    /// and invalidate explicitly on the few events that can change it
    /// (Browse AoE3, uninstall completion).
    /// </summary>
    private bool IsAoe3Detected()
    {
        return _aoe3DetectedCache ??= GameLauncher.FindAoe3Install(_config) != null;
    }

    /// <summary>
    /// Drop the AoE3-detected cache so the next call re-scans. Cheap enough
    /// to invoke after any user action that might have changed where the
    /// launcher should look (manual path picker, uninstall flow).
    /// </summary>
    private void InvalidateAoe3DetectedCache() => _aoe3DetectedCache = null;

    /// <summary>
    /// Drop the cached CheckResult for the currently active mod so the next
    /// CheckAsync runs a fresh manifest fetch / install-state probe. Called
    /// from every flow that mutates the active mod's on-disk state
    /// (install, update, uninstall, manual folder pick) and from the user's
    /// explicit "Check for updates" entry so a refresh button doesn't just
    /// re-render stale cached data.
    /// </summary>
    private void InvalidateActiveModCheckCache()
    {
        ForgetCheckResult(_updateService.Profile.Id);
    }

    private void RefreshStatusCard()
    {
        var profile = _updateService.Profile;
        // AoE3 detection is GLOBAL, not per-mod: we're asking "is Age of
        // Empires III installed on this machine at all?", not "does the
        // active mod's specific .exe exist?". Otherwise switching to a
        // community mod whose GameExecutable is some custom .exe (e.g. a
        // demo mod with executable="test.exe") would flip the badge to
        // "AoE3 not found" even when the user has AoE3 perfectly installed.
        // The launcher-state below (mod-installed / version / pending
        // updates) still uses mod-specific lookups; only the AoE3 badge is
        // global.
        bool aoe3Detected = IsAoe3Detected();

        // Default labels for the two version rows. The actual numbers come
        // from CurrentVersion / LatestVersion below.
        StatusCardControl.StateLabel = Strings.Get("StatusCardState");
        StatusCardControl.InstalledLabel = Strings.Get("StatusCardCurrentVersion");
        StatusCardControl.LatestLabel = Strings.Get("StatusCardLatestVersion");

        // ---- Pick state badge text + color ----
        // Priority: AoE3 missing > Not installed > Update interrupted >
        // Update available > Ready.
        string stateKey;
        string stateColor;
        if (!aoe3Detected)
        {
            stateKey = "IdleStateGameMissing";
            stateColor = "#e63950";
        }
        else if (!_modIsInstalled)
        {
            stateKey = "StatusCardNotInstalled";
            stateColor = "#e63950";
        }
        else if (_modIsInstalled
            && _updateService.CurrentVersion == null
            && _updateService.Profile.UpdateMechanism == ModUpdateMechanism.WolPatcher)
        {
            stateKey = "IdleStateUnknownVersion";
            stateColor = "#e63950";
        }
        else if (_pendingDownloads.Count > 0
            && _updateService.CurrentVersion?.Ver != null
            && _updateService.LatestVersion?.Ver != null)
        {
            stateKey = "IdleStateUpdateAvailable";
            stateColor = "#d4a04a";
        }
        else
        {
            stateKey = "StatusCardInstalled";
            stateColor = "#9bd99b";
        }
        var stateBrush = SafeBrush(stateColor, "#9bd99b");
        StatusCardControl.StateText = Strings.Get(stateKey);
        StatusCardControl.StateForeground = stateBrush;

        // ---- Version numbers ----
        StatusCardControl.CurrentVersion = _updateService.CurrentVersion?.Ver ?? "—";
        StatusCardControl.LatestVersion = _updateService.LatestVersion?.Ver ?? "—";

        // Resync the cinema-dashboard version chip — the StatusCard
        // re-paint flow is the canonical "we just learned a new
        // version" point (called by RefreshStatusCard which runs after
        // CheckAsync and after install/update/uninstall). Without this
        // the chip would stay hidden until the user manually switches
        // mods (which is when RefreshActiveModBanner gets called).
        if (DashboardVersionChip != null)
        {
            var ver = _updateService.CurrentVersion?.Ver;
            if (!string.IsNullOrWhiteSpace(ver))
            {
                DashboardVersionText.Text = ver.StartsWith("v", StringComparison.OrdinalIgnoreCase)
                    ? ver
                    : "v" + ver;
                DashboardVersionChip.Visibility = Visibility.Visible;
            }
            else
            {
                DashboardVersionChip.Visibility = Visibility.Collapsed;
            }
        }
        RefreshActiveCopyChip();

        // ---- AoE3 missing row ----
        if (!aoe3Detected)
        {
            StatusCardControl.AoE3MissingVisible = true;
            StatusCardControl.AoE3MissingMessage = Strings.Get("IdleStateGameMissing");
            StatusCardControl.BrowseAoE3ButtonContent = Strings.Get("BtnFindAoE3");
        }
        else
        {
            StatusCardControl.AoE3MissingVisible = false;
        }
    }

    /// <summary>
    /// Paints the bottom progress panel in its idle look — a neutral
    /// "Listo para operaciones" message with a gray dot. The panel only
    /// transforms into the colored running state when an operation
    /// actually starts (StartProgressPanel).
    /// </summary>
    private void RefreshIdleProgressPanel()
    {
        // While an op is running we don't repaint the idle look — the
        // operation tone owns the panel until it auto-reverts.
        if (_progressState != ProgressState.Idle) return;

        ProgressPanelControl.ProgressActionsRow.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Collapsed;

        // Neutral idle: gray panel chrome, gray dot icon, generic message.
        ProgressPanelControl.OuterBorder.Background = SafeBrush("#22252c", "#22252c");
        ProgressPanelControl.OuterBorder.BorderBrush = SafeBrush("#3a3d44", "#3a3d44");
        ProgressPanelControl.ProgressIcon.Text = "○";
        ProgressPanelControl.ProgressIcon.Foreground = SafeBrush("#888", "#888");
        // Idle layout: the dot stays put on the left as a decoration,
        // and the title block (title + subtitle) floats to the centre of
        // the whole panel for true visual symmetry. The Grid that holds
        // them is a single-cell overlay (see XAML), so centering the
        // title means "centred in the panel," not "centred in a column."
        // StartProgressPanel switches the title block back to Left with a
        // left-margin so the operation title sits next to the dot.
        ProgressPanelControl.ProgressTitleStack.HorizontalAlignment = HorizontalAlignment.Center;
        ProgressPanelControl.ProgressTitleStack.Margin = new Thickness(0);
        ProgressPanelControl.ProgressPanelLabel.Foreground = SafeBrush("#888", "#888");
        ProgressPanelControl.ProgressPanelLabel.Text = Strings.Get("ProgressIdleHeader");
        ProgressPanelControl.ProgressTitleText.Text = Strings.Get("ProgressIdleTitle");
        ProgressPanelControl.ProgressStepText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        // Idle state: revert the dashboard bar to its style-default
        // dorado gradient + reset the label/icon back to AccentBrush gold so the
        // strip doesn't keep the previous operation's colour after it finishes.
        //
        // The BAR uses ClearValue because its gold gradient genuinely comes from
        // the ShimmerProgressBar style, so dropping the local brush falls back to it.
        //
        // The ICON and LABEL must be ASSIGNED, not cleared, and the difference is the
        // whole bug: their gold is a LOCAL value written in MainWindow.xaml, not a
        // style setter. ClearValue therefore removed the only thing painting them and
        // let TextBlock.Foreground fall back to its WPF default — BLACK — on top of
        // the darkest corner of the hero image. Measured on a real capture: "Ready for
        // operations" rendered at 1.05:1 against its background, i.e. invisible, while
        // the VELOCIDAD/TIEMPO RESTANTE labels beside it sat at a normal light grey.
        // The old comment said it "falls back to the style setter"; there is no
        // implicit TextBlock style in this app, which is what made it wrong.
        if (DashboardProgressBar != null)
        {
            DashboardProgressBar.ClearValue(System.Windows.Controls.ProgressBar.ForegroundProperty);
        }
        var idleTone = (System.Windows.Media.Brush)FindResource("AccentBrush");
        if (DashboardProgressIcon != null)
        {
            DashboardProgressIcon.Foreground = idleTone;
            // And the glyph: the colour was reset but the last operation's glyph stayed, so the
            // idle strip showed a wrench after a repair and an error mark after a failure.
            DashboardProgressIcon.Text = IdleProgressGlyph;
        }
        if (DashboardProgressLabel != null)
        {
            DashboardProgressLabel.Foreground = idleTone;
        }

        // Mirror into the visible cinema-dashboard progress strip.
        SyncDashboardProgressFromLegacyPanel();
    }

    /// <summary>
    /// Convenience: refreshes both the status card and the idle progress
    /// panel together. Most callers want both updated whenever mod state
    /// changes (CheckAsync result, mod switch, install/uninstall finish).
    /// </summary>
    private void RefreshIdlePanel()
    {
        RefreshStatusCard();
        RefreshIdleProgressPanel();
    }

    /// <summary>
    /// Copies the (hidden) legacy ProgressPanelControl state into the
    /// visible cinema-dashboard progress strip. The legacy panel still
    /// owns the source of truth for everything install/update related
    /// — call this whenever its values change so the dashboard mirrors
    /// it. Idle state shows "—" placeholders; running state shows live
    /// speed/eta/percent so the user can read progress without leaving
    /// the cinema view.
    /// </summary>
    private void SyncDashboardProgressFromLegacyPanel()
    {
        if (DashboardProgressLabel == null) return;

        // The strip ALWAYS shows the current op, on every mod's dashboard — its title already
        // names the mod ("Installing Wars of Liberty"), which is exactly the "what's installing
        // in the background" indicator. The displayed mod's PLAY stays live via the per-install
        // gate (RefreshOperationGate), so showing the op here doesn't block playing another mod.
        var idle = _progressState == ProgressState.Idle;
        DashboardProgressLabel.Text = idle
            ? Strings.Get("ProgressIdleTitle")
            : ProgressPanelControl.ProgressTitleText.Text ?? string.Empty;
        // Idle: the strip's secondary line is the launcher's ONLY visible status surface — see
        // _statusMessage. Running: the progress step wins, because what an operation is doing right
        // now matters more than whatever was last reported before it started.
        // A failed or cancelled operation explains itself in the legacy panel's message box,
        // which sits inside the collapsed LegacyPlayContent — so the player used to see "Operation
        // failed" and nothing else. Mirror the reason here.
        bool ended = _progressState is ProgressState.Error or ProgressState.Cancelled;
        // A finished operation says what it did in the legacy panel's SUBTITLE (ShowProgressCompleted
        // blanks the step line), so the strip used to show "Completed" over an empty line and the
        // result of a repair was never on screen at all.
        bool completed = _progressState == ProgressState.Completed;
        DashboardProgressSubtitle.Text = idle
            ? _statusMessage
            : ended && !string.IsNullOrWhiteSpace(ProgressPanelControl.ProgressMessageText.Text)
                ? ProgressPanelControl.ProgressMessageText.Text
                : completed && !string.IsNullOrWhiteSpace(ProgressPanelControl.ProgressSubtitleText.Text)
                    ? ProgressPanelControl.ProgressSubtitleText.Text
                    : ProgressPanelControl.ProgressStepText.Text ?? string.Empty;
        DashboardProgressSpeed.Text = string.IsNullOrEmpty(ProgressPanelControl.SpeedText.Text)
            ? "—"
            : ProgressPanelControl.SpeedText.Text;
        DashboardProgressEta.Text = string.IsNullOrEmpty(ProgressPanelControl.EtaText.Text)
            ? "—"
            : ProgressPanelControl.EtaText.Text;
        DashboardProgressPercent.Text = string.IsNullOrEmpty(ProgressPanelControl.OverallBytesText.Text)
            ? "—"
            : ProgressPanelControl.OverallBytesText.Text;

        // ProgressBar mirrors the OverallProgress value (single-bar
        // progress in the cinema view — the legacy panel has both
        // patch + overall but the user-facing summary is "overall").
        DashboardProgressBar.IsIndeterminate = ProgressPanelControl.OverallProgress.IsIndeterminate;
        DashboardProgressBar.Value = ProgressPanelControl.OverallProgress.Value;
        LibraryDownloadBar.IsIndeterminate = ProgressPanelControl.OverallProgress.IsIndeterminate;

        // Pause/Cancel actions follow the legacy
        // ProgressRunningActions row exactly: visible whenever the
        // legacy panel would show its inline pause/cancel buttons.
        // Cancel is always enabled while visible; Pause inherits the
        // legacy button's enablement (some operations like extracting
        // or verifying can't be paused — only the download phase can).
        if (DashboardProgressActions != null)
        {
            // Pause/Cancel follow the op wherever it's shown, so the background op can be
            // paused/cancelled from any mod's dashboard.
            bool running = ProgressPanelControl.ProgressRunningActions.Visibility == Visibility.Visible;
            bool canRetry = ended && _progressRetryAction != null
                            && ProgressPanelControl.ProgressActionRetry.Visibility == Visibility.Visible;
            DashboardProgressActions.Visibility = running || canRetry ? Visibility.Visible : Visibility.Collapsed;
            DashboardPauseButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            DashboardCancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            DashboardRetryButton.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
            DashboardRetryButton.ToolTip = TooltipHelper.Wrap(Strings.Get("BtnRetry"));
            DashboardPauseButton.IsEnabled = ProgressPanelControl.PauseButton.IsEnabled;
            DashboardCancelButton.IsEnabled = ProgressPanelControl.CancelButton.IsEnabled;

            // Pause↔Resume icon flip. The legacy button stores the
            // current state in its Content (BtnResume vs BtnPause
            // string), but reading those localized strings back is
            // fragile, so we infer from IsEnabled + the bar's
            // indeterminate state. Simpler & more robust: when the
            // legacy panel labelled itself "Reanudar", show the
            // Play glyph; otherwise the Pause glyph.
            DashboardPauseButtonIcon.Text = Strings.Get(string.Equals(
                ProgressPanelControl.PauseButton.Content?.ToString(),
                Strings.Get("BtnResume"), StringComparison.Ordinal)
                ? "LibCardResume"
                : "LibCardPause");
        }
        RefreshLibraryProgress();
    }

    // -- Rotating dashboard hero (crossfade) ---------------------------------
    //
    // The dashboard background is two stacked Borders: DashboardBgFill (base,
    // always opaque) and DashboardBgFillB (overlay, opacity 0 at rest). To
    // advance, we paint the next hero into the overlay and fade it in; when the
    // fade completes we copy that brush onto the base and snap the overlay back
    // to 0 with no flicker. A single mod with one hero (or none) never starts
    // the timer — byte-for-byte the old static behaviour.
    private const int HeroRotateSeconds = 7;
    private const double HeroCrossfadeSeconds = 1.1;
    private const int HeroDecodeWidth = 2560;   // cap 4K heroes so RAM stays bounded
    private System.Windows.Threading.DispatcherTimer? _heroRotateTimer;
    private List<string> _heroRotateList = new();
    private int _heroRotateIndex;
    private System.Windows.Media.ImageBrush? _heroBrush;
    private System.Windows.Media.ImageBrush? _heroBlurBrush;
    private string? _heroBrushSource;

    /// <summary>
    /// Resolves the active mod's effective hero list and paints the dashboard
    /// background. Rotating heroes win; else the single hero; else the banner;
    /// else a neutral gradient — each preferring the cached local file and
    /// falling back to the live catalog URL
    /// (<see cref="ModProfile.ResolveHeroSources"/>, so a just-activated mod
    /// paints immediately while its disk cache fills). With 2+ heroes it
    /// (re)starts the crossfade rotation.
    /// </summary>
    private void ApplyDashboardHero(ModProfile profile)
    {
        if (DashboardBgFill == null) return;

        // Stop any in-flight rotation/animation before repainting (mod switch).
        StopHeroRotation();

        ModAssetCacheService.PrimeHeroPaths(profile);
        var heroes = profile.ResolveHeroSources().ToList();

        // Paint the first frame (or the gradient fallback) on the base layer.
        var first = heroes.Count > 0 ? HeroBrushFor(heroes[0]) : null;
        PaintLibraryCover(profile, heroes, first);
        if (DashboardBgFillB != null)
        {
            DashboardBgFillB.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
            DashboardBgFillB.Opacity = 0;
            DashboardBgFillB.Background = null;
        }

        // Rotate only when there are 2+ real heroes AND the overlay layer exists.
        _heroRotateList = (first != null && heroes.Count >= 2 && DashboardBgFillB != null
                           && _config.ShowModImage && !LibraryReducedEffects)
            ? heroes
            : new List<string>();
        _heroRotateIndex = 0;
        UpdateHeroRotationTimer();
    }

    /// <summary>Starts the rotation timer when eligible (2+ heroes, dashboard visible); stops it otherwise.</summary>
    private void UpdateHeroRotationTimer()
    {
        bool eligible = _heroRotateList.Count >= 2 && PlayView != null && PlayView.IsVisible && WindowState != WindowState.Minimized;
        if (eligible)
        {
            if (_heroRotateTimer == null)
            {
                _heroRotateTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(HeroRotateSeconds),
                };
                _heroRotateTimer.Tick += HeroRotateTimer_Tick;
            }
            if (!_heroRotateTimer.IsEnabled) _heroRotateTimer.Start();
        }
        else
        {
            _heroRotateTimer?.Stop();
        }
    }

    /// <summary>Stops the rotation and clears the list (used on mod switch / no-hero).</summary>
    private void StopHeroRotation()
    {
        _heroRotateTimer?.Stop();
        _heroRotateList = new List<string>();
        _heroRotateIndex = 0;
    }

    private void HeroRotateTimer_Tick(object? sender, EventArgs e)
    {
        if (_heroRotateList.Count < 2 || DashboardBgFill == null || DashboardBgFillB == null)
        {
            _heroRotateTimer?.Stop();
            return;
        }

        _heroRotateIndex = (_heroRotateIndex + 1) % _heroRotateList.Count;
        var next = BuildHeroFillBrush(_heroRotateList[_heroRotateIndex]);
        if (next == null) return;   // skip a bad frame; try again next tick

        DashboardBgFillB.Background = next;
        var fade = new System.Windows.Media.Animation.DoubleAnimation(
            0.0, 1.0, TimeSpan.FromSeconds(HeroCrossfadeSeconds));
        fade.Completed += (_, __) =>
        {
            // Snap the base to the new image, then hide the overlay with no flicker.
            DashboardBgFill.Background = next;
            DashboardBgFillB.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
            DashboardBgFillB.Opacity = 0;
        };
        DashboardBgFillB.BeginAnimation(System.Windows.UIElement.OpacityProperty, fade);
    }

    /// <summary>The cover on screen is painted again by every refresh. Each decode is 8 MB outside the
    /// managed heap, so a picture left behind stays in memory until a collection that a launcher at
    /// rest may not run for hours.</summary>
    private System.Windows.Media.ImageBrush? HeroBrushFor(string uri)
    {
        if (_heroBrush != null && string.Equals(uri, _heroBrushSource, StringComparison.Ordinal))
            return _heroBrush;

        // Going back to a mod seen moments ago used to decode its cover again (~25 ms on a fast PC,
        // far more on a slow one) and blur it again: only the cover on screen was kept. The last
        // HeroCacheSize local covers are kept now, each with its blurred twin.
        var cached = _heroCache.FindIndex(e => string.Equals(e.Uri, uri, StringComparison.Ordinal));
        if (cached >= 0)
        {
            var hit = _heroCache[cached];
            _heroCache.RemoveAt(cached);
            _heroCache.Insert(0, hit);
            _heroBrush = hit.Brush;
            _heroBrushSource = uri;
            _heroBlurBrush = hit.Blur;
            return hit.Brush;
        }

        var brush = BuildHeroFillBrush(uri);
        _heroBrush = brush;
        _heroBrushSource = brush != null ? uri : null;
        _heroBlurBrush = null;
        if (brush != null)
        {
            _heroCache.Insert(0, (uri, brush, null));
            if (_heroCache.Count > HeroCacheSize) _heroCache.RemoveAt(_heroCache.Count - 1);
            // A remote cover (a mod not installed) is kept too, but only while its download has not
            // failed: a failed one must be asked for again, not served blank from here.
            if (brush.ImageSource is System.Windows.Media.Imaging.BitmapImage { IsDownloading: true } remote)
                remote.DownloadFailed += (_, _) => ForgetHeroCover(brush);
        }
        return brush;
    }

    /// <summary>The covers kept for going back to a recent mod. Each decode is up to ~15 MB outside
    /// the managed heap (2560 px), so the list is short: the cover on screen and the three before it.</summary>
    private const int HeroCacheSize = 4;

    private void ForgetHeroCover(System.Windows.Media.ImageBrush brush)
    {
        _heroCache.RemoveAll(e => ReferenceEquals(e.Brush, brush));
        if (ReferenceEquals(_heroBrush, brush))
        {
            _heroBrush = null;
            _heroBrushSource = null;
            _heroBlurBrush = null;
        }
    }
    private readonly List<(string Uri, System.Windows.Media.ImageBrush Brush, System.Windows.Media.ImageBrush? Blur)> _heroCache = new();

    /// <summary>The blurred twin of a kept cover, so going back does not blur it again.</summary>
    private void RememberHeroBlur(System.Windows.Media.ImageBrush cover, System.Windows.Media.ImageBrush blur)
    {
        var i = _heroCache.FindIndex(e => ReferenceEquals(e.Brush, cover));
        if (i >= 0) _heroCache[i] = (_heroCache[i].Uri, cover, blur);
    }

    /// <summary>A file replaced under the same name has to be read again.</summary>
    private void ForgetHeroBrush()
    {
        _heroBrush = null;
        _heroBrushSource = null;
        _heroBlurBrush = null;
        _heroCache.Clear();
    }

    /// <summary>Builds a Stretch.Fill hero brush with a decode cap (4K → bounded RAM, crisp downscale).</summary>
    private static System.Windows.Media.ImageBrush? BuildHeroFillBrush(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        try
        {
            var sourceUri = new Uri(uri, UriKind.RelativeOrAbsolute);
            bool isHttp = uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                          || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            // IgnoreImageCache so a same-name catalog replacement repaints (mirrors
            // TryLoadTileImage) — local files only; for a remote hero WPF's per-URI
            // cache is the session dedupe. Only cap the decode when the source is
            // wider than the cap, so a 1080p/1440p hero decodes native (no
            // upscale); a 4K hero downscales to HeroDecodeWidth. HighQuality
            // scaling (set on the host Borders in XAML) keeps the result crisp.
            // (TryGetImageWidth is null for remote → a live-painted hero decodes
            // native, an accepted cost of the no-disk-cache policy.)
            if (!isHttp)
                bmp.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreImageCache;
            var nativeWidth = TryGetImageWidth(uri);
            if (nativeWidth is int w && w > HeroDecodeWidth
                && !uri.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                bmp.DecodePixelWidth = HeroDecodeWidth;
            bmp.UriSource = sourceUri;
            bmp.EndInit();
            if (bmp.CanFreeze) bmp.Freeze();
            var brush = new System.Windows.Media.ImageBrush(bmp)
            {
                Stretch = System.Windows.Media.Stretch.Fill,
            };
            // Not frozen: UpdateLibraryCover sets its Viewbox when the window changes size.
            return brush;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Hero image load failed for '{uri}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Cheap metadata-only read of an on-disk image's pixel width (null for pack:// / http(s) or on error).</summary>
    private static int? TryGetImageWidth(string uri)
    {
        try
        {
            if (uri.StartsWith("pack:", StringComparison.OrdinalIgnoreCase)
                || uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
            using var fs = System.IO.File.OpenRead(uri);
            var frame = System.Windows.Media.Imaging.BitmapFrame.Create(
                fs,
                System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                System.Windows.Media.Imaging.BitmapCacheOption.None);
            return frame.PixelWidth;
        }
        catch { return null; }
    }

    private System.Windows.Media.Brush BuildNeutralHeroGradient()
    {
        var neutralGradient = new System.Windows.Media.LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1),
        };
        neutralGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
            ((System.Windows.Media.SolidColorBrush)Brush("#131313")).Color, 0));
        neutralGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
            ((System.Windows.Media.SolidColorBrush)Brush("#201f1f")).Color, 1));
        neutralGradient.Freeze();
        return neutralGradient;
    }

    /// <summary>
    /// Paints the active mod's banner area at the top of the left sidebar.
    /// Resolution order: cached community banner (1200×300) → built-in
    /// pack URI (used by WoL — strictly speaking it's the icon, but it
    /// fills the tile cleanly when there's no purpose-built banner) →
    /// synthetic gradient driven by the profile's accent colour, so the
    /// area always feels mod-specific even when no image is present.
    /// The TitleText/SubtitleText overlay sits on top, set elsewhere
    /// from <see cref="ApplyLanguage"/>.
    /// </summary>
    private void RefreshActiveModBanner()
    {
        var profile = _updateService.Profile;
        // Subtle dark-to-accent gradient as the default. If the profile ships
        // a banner image, layer the image on top with UniformToFill stretch.
        var accent = SafeBrush(profile.AccentColor, "#3a3d44");
        var gradient = new System.Windows.Media.LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1),
        };
        gradient.GradientStops.Add(new System.Windows.Media.GradientStop(
            ((System.Windows.Media.SolidColorBrush)Brush("#22252c")).Color, 0));
        gradient.GradientStops.Add(new System.Windows.Media.GradientStop(
            ((System.Windows.Media.SolidColorBrush)accent).Color, 1));

        // Prefer the community banner (cached local → live catalog URL);
        // otherwise the built-in tile image (BannerImage — this small sidebar
        // tile is the one banner surface where the packed .ico still looks
        // fine). All paths flow through TryLoadTileImage.
        var imgBrush = TryLoadTileImage(profile.ResolveBannerSource() ?? profile.BannerImage, StripDecodeWidth);
        if (imgBrush != null)
        {
            // Show the image plus a dark vignette gradient for legible text.
            ActiveModBanner.HostBackground = imgBrush;
        }
        else
        {
            ActiveModBanner.HostBackground = gradient;
        }

        // Mirror the active mod into the visible cinema dashboard. The
        // legacy HeroBanner stays alive inside LegacyPlayContent (hidden
        // — it owns a bunch of state references the rest of the code-
        // behind still touches), but the user actually sees DashboardBgFill
        // / DashboardTitleText / DashboardDescText. Title is upper-cased
        // for the cinematic feel; description falls back to the profile
        // subtitle when no description was supplied by the catalog.
        //
        // The cinema dashboard background fallback uses a NEUTRAL dark
        // gradient (BgBase → BgPanelAlt) — NOT the per-mod accent — so
        // a missing banner never paints the hero panel red when WoL is
        // active. The hero stays imperial/dorado regardless of which
        // mod is selected, matching the Stitch redesign brief. Per-mod
        // colour only shows up via the actual hero/banner image.
        //
        // Hero resolution priority for the dashboard (highest first, each
        // step preferring cached local over live catalog URL — see
        // ModProfile.ResolveHeroSources):
        //   1. Hero image(s) — 1920×1080 (the right tool for a full-bleed
        //      dashboard panel)
        //   2. Banner — 1200×300 (will look slightly stretched on the
        //      dashboard but better than no image)
        //   3. Neutral dark gradient — the fallback when the mod ships
        //      neither hero nor banner
        // BannerImage (the mod's .ico) is deliberately NOT used here
        // because a 256×256 square icon stretched to a 1920-wide panel
        // looks heavily distorted.
        ApplyDashboardHero(profile);
        if (DashboardTitleText != null)
        {
            // Stack a "Game: Subtitle"-style name onto two lines in the hero
            // so it reads vertically instead of sprawling across (and
            // clipping) the panel width — e.g. "Age of Empires III: The Asian
            // Dynasties" renders as "AGE OF EMPIRES III:" / "THE ASIAN
            // DYNASTIES". The colon stays on the first line (we break right
            // after it). Names without a "colon + space" (Wars of Liberty,
            // Improvement Mod) stay on a single line. The canonical
            // DisplayName is untouched; this only affects the hero render.
            DashboardTitleText.Text = profile.DisplayName ?? string.Empty;
            LibraryTitleShadow.Text = DashboardTitleText.Text;
            LibraryAuthorText.Text = profile.Author ?? string.Empty;
            LibraryAuthorText.Visibility = string.IsNullOrWhiteSpace(profile.Author)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
        if (DashboardIconHost != null)
        {
            // Mod/game icon above the title. Same resolution as the Workshop
            // tiles (cached catalog icon.png → live catalog URL → built-in
            // packed icon); collapses to nothing when the mod ships no icon.
            var iconBrush = TryLoadTileImage(profile.ResolveIconSource());
            DashboardIconHost.Background = iconBrush;
            DashboardIconHost.Visibility = iconBrush != null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        if (DashboardDescText != null)
        {
            // Description is a Dictionary<lang, text> on the profile;
            // resolve against the active UI language with an "en" fallback,
            // then fall back to the short Subtitle ("Launcher", "AoE3:TAD
            // overhaul", …) if no localized description was supplied.
            var lang = _config.Language ?? "en";
            string? localized = null;
            if (profile.Description != null)
            {
                if (!profile.Description.TryGetValue(lang, out localized))
                    profile.Description.TryGetValue("en", out localized);
            }
            DashboardDescText.Text = !string.IsNullOrWhiteSpace(localized)
                ? localized!
                : (profile.Subtitle ?? string.Empty);
        }
        if (DashboardChangeModButtonText != null)
        {
            // Locale-aware "SWITCH GAME" / "CAMBIAR JUEGO" label.
            DashboardChangeModButtonText.Text = Strings.Get("DashboardChangeMod");
        }
        // Version chip — installed version (CurrentVersion) of the
        // active mod. Hidden when no version is known yet (fresh
        // machine before CheckAsync ran, or mod not installed). The
        // "v " prefix is added defensively when the version string
        // doesn't already start with one — some catalog manifests
        // ship "1.0.0", others "v1.0.0".
        if (DashboardVersionChip != null)
        {
            var ver = _updateService?.CurrentVersion?.Ver;
            if (!string.IsNullOrWhiteSpace(ver))
            {
                DashboardVersionText.Text = ver.StartsWith("v", StringComparison.OrdinalIgnoreCase)
                    ? ver
                    : "v" + ver;
                DashboardVersionChip.Visibility = Visibility.Visible;
            }
            else
            {
                DashboardVersionChip.Visibility = Visibility.Collapsed;
            }
        }
        RefreshActiveCopyChip();

        // Kick the disk-cache fill unconditionally: this runs on every
        // activation, and the ACTIVE mod is always cache-eligible, so a
        // just-activated mod that was painting live from its catalog URLs
        // gets its assets written to disk here (the "needs X" gates are gone —
        // with live URL painting the brushes are never null, so a needs-based
        // gate would never fire again). EnsureModAssetsAsync itself gates on
        // installed/active/operating and dedupes per session.
        _ = EnsureModAssetsAsync(profile);
    }

    // ------------------------------------------------------------------------
    // News feed — fetched from the catalog repo's news.json on startup and
    // rendered as cards in the Noticias tab. Defensive: a failed fetch just
    // leaves the existing placeholder in place.
    // ------------------------------------------------------------------------

    private async Task RefreshNewsAsync()
    {
        try
        {
            var feed = await new NewsService().FetchAsync(_config.NewsUrl);
            await Dispatcher.InvokeAsync(() => RenderNews(feed));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"RefreshNewsAsync failed: {ex.Message}");
        }
    }

    private void RenderNews(NewsFeed? feed)
    {
        MainTabsControl.NewsCardsPanel.Children.Clear();

        var items = feed?.Items;
        if (items == null || items.Count == 0)
        {
            MainTabsControl.NewsPlaceholderText.Visibility = Visibility.Visible;
            return;
        }

        // Filter by active mod when the entry has a modIds list; sort
        // newest-first by PublishedAt (ISO-8601 strings sort correctly).
        var activeId = _updateService.Profile.Id;
        var filtered = items
            .Where(i => i.ModIds == null || i.ModIds.Count == 0 ||
                        i.ModIds.Exists(m => string.Equals(m, activeId, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(i => i.PublishedAt, StringComparer.Ordinal)
            .ToList();

        if (filtered.Count == 0)
        {
            MainTabsControl.NewsPlaceholderText.Visibility = Visibility.Visible;
            return;
        }

        MainTabsControl.NewsPlaceholderText.Visibility = Visibility.Collapsed;
        foreach (var item in filtered)
        {
            MainTabsControl.NewsCardsPanel.Children.Add(BuildNewsCard(item));
        }
    }

    private FrameworkElement BuildNewsCard(NewsItem item)
    {
        // Locale-aware title / body. Falls back to the top-level values when
        // the requested language isn't present in item.Locale.
        var lang = _config.Language ?? "en";
        var title = item.Title;
        var body = item.Body;
        if (item.Locale != null && item.Locale.TryGetValue(lang, out var loc))
        {
            if (!string.IsNullOrWhiteSpace(loc.Title)) title = loc.Title;
            if (!string.IsNullOrWhiteSpace(loc.Body)) body = loc.Body;
        }

        var stack = new System.Windows.Controls.StackPanel();

        stack.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = title,
            FontSize = (double)FindResource("FontSizeSubtitle"),
            FontWeight = FontWeights.SemiBold,
            Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
            TextWrapping = TextWrapping.Wrap,
        });

        var when = FormatPublishedAt(item.PublishedAt, lang);
        if (!string.IsNullOrEmpty(when))
        {
            stack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = when,
                FontSize = (double)FindResource("FontSizeCaption"),
                Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                Margin = new Thickness(0, 2, 0, 6),
            });
        }

        if (!string.IsNullOrWhiteSpace(body))
        {
            stack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = body,
                FontSize = (double)FindResource("FontSizeBody"),
                Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        // Optional "Read more" link — http/https only so a malformed feed
        // can't ship a file:// or javascript: URL that opens elsewhere.
        if (!string.IsNullOrWhiteSpace(item.Link) &&
            Uri.TryCreate(item.Link, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = Strings.Get("NewsReadMore"),
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (System.Windows.Media.Brush)FindResource("InfoBrush"),
                FontSize = (double)FindResource("FontSizeCaption"),
                FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            btn.Click += (_, _) =>
            {
                try
                {
                    Services.HarnessMode.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = uri.ToString(),
                        UseShellExecute = true,
                    });
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"News link open failed: {ex.Message}");
                }
            };
            stack.Children.Add(btn);
        }

        return new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("BgPanel"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
            Child = stack,
        };
    }

    /// <summary>
    /// "5 days ago", "Today", or the absolute date — depending on age and
    /// whether the timestamp parsed. Falls back to the raw string when
    /// PublishedAt isn't a valid ISO-8601.
    /// </summary>
    private static string FormatPublishedAt(string isoTimestamp, string lang)
    {
        if (string.IsNullOrWhiteSpace(isoTimestamp)) return "";
        if (!DateTime.TryParse(isoTimestamp, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var when))
        {
            return isoTimestamp;
        }

        var days = (int)(DateTime.UtcNow - when).TotalDays;
        bool es = string.Equals(lang, "es", StringComparison.OrdinalIgnoreCase);
        if (days < 1) return es ? "Hoy" : "Today";
        if (days == 1) return es ? "Ayer" : "Yesterday";
        if (days < 30) return es ? $"Hace {days} días" : $"{days} days ago";
        return when.ToLocalTime().ToString(es ? "d MMM yyyy" : "MMM d, yyyy",
            System.Globalization.CultureInfo.GetCultureInfo(es ? "es" : "en"));
    }

    // ------------------------------------------------------------------------
    // Mod assets — lazy download + cache for community-mod icons/banners.
    // ------------------------------------------------------------------------

    /// <summary>
    /// Profile ids we've already kicked an asset fetch for in this session.
    /// Keeps us from hammering GitHub each time RefreshModCards re-runs
    /// (every mod switch, every catalog refresh) while a download is in
    /// flight or after one cleanly failed (network down, rate-limited,
    /// HTTP 404). The cache itself is durable — a second launcher session
    /// finds the file already on disk via <see cref="ModAssetCacheService"/>
    /// and skips the network entirely.
    /// </summary>
    private readonly HashSet<string> _assetFetchAttempted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Per-session guard so a mod's gallery screenshots are fetched at most once
    /// (the detail panel can re-open many times). Separate from
    /// <see cref="_assetFetchAttempted"/> so opening a detail doesn't block the
    /// icon/banner fetch and vice-versa.
    /// </summary>
    private readonly HashSet<string> _screenshotFetchAttempted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Profile ids whose shortcut icons we've already tried to heal this
    /// session. Older installs wrote a <c>.png</c> path into the desktop /
    /// Start Menu <c>.lnk</c> IconLocation (which Windows can't render — it
    /// falls back to the exe icon); once per mod per session we repoint such
    /// shortcuts at a real <c>.ico</c>. See
    /// <see cref="Services.NativeInstallService.TryHealShortcutIcons"/>.
    /// </summary>
    private readonly HashSet<string> _shortcutHealAttempted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Fire-and-forget background task that downloads any missing icon and
    /// banner for <paramref name="profile"/> into the on-disk cache, then
    /// re-renders the affected UI on completion. Idempotent on repeated
    /// calls within a session — only one fetch attempt is made per profile
    /// (see <see cref="_assetFetchAttempted"/>); the on-disk cache means
    /// subsequent launcher sessions short-circuit to the local file
    /// without hitting the network.
    ///
    /// All errors are silently swallowed (logged via DiagnosticLog).
    /// Failure leaves <c>LocalIconPath</c> / <c>LocalBannerPath</c> null
    /// and the UI stays on its monogram / gradient fallbacks — the
    /// launcher remains fully functional offline.
    /// </summary>
    private async Task EnsureModAssetsAsync(ModProfile profile)
    {
        if (string.IsNullOrEmpty(profile.Id)) return;
        // Disk-cache gate — BEFORE the session guard, so an ineligible mod
        // doesn't consume its one attempt: when it later becomes eligible
        // (installed / activated) the same call sites re-enter here and the
        // fetch actually runs. Non-eligible mods paint live from the catalog
        // URL (ModProfile.Resolve*Source) and never touch mod-assets\.
        if (!ShouldCacheAssetsToDisk(profile)) return;
        // Don't pile up parallel fetches for the same profile if
        // RefreshModCards/RefreshActiveModBanner both fire it within a
        // single session, or if RefreshModCards re-runs while a fetch
        // is still in flight.
        if (!_assetFetchAttempted.Add(profile.Id)) return;

        var cache = new ModAssetCacheService();

        // --- Phase 1: fast resolve from disk (no network on a warm cache) ----
        // Reconcile EVERY role against the CURRENT url — including a null url,
        // which means the catalog removed that image: GetXPathAsync purges the
        // cached file and returns null, so the stale image disappears (the UI
        // falls back to the monogram / gradient). A changed extension/URL
        // re-downloads; an unchanged warm cache returns instantly with no net.
        bool changed = false;
        try
        {
            var icon = await cache.GetIconPathAsync(profile.Id, profile.IconUrl);
            if (!PathEquals(icon, profile.LocalIconPath)) { profile.LocalIconPath = icon; changed = true; }

            var banner = await cache.GetBannerPathAsync(profile.Id, profile.BannerUrl);
            if (!PathEquals(banner, profile.LocalBannerPath)) { profile.LocalBannerPath = banner; changed = true; }

            // Hero image — the large 1920×1080 dashboard background. When
            // present, RefreshActiveModBanner prefers it over the (smaller,
            // 1200×300) banner for the dashboard surface.
            var hero = await cache.GetHeroImagePathAsync(profile.Id, profile.HeroImageUrl);
            if (!PathEquals(hero, profile.LocalHeroImagePath)) { profile.LocalHeroImagePath = hero; changed = true; }

            // Rotating heroes — when the catalog declares heroImages, fetch the
            // whole set (cached as hero-{i}); the dashboard cycles them with a
            // crossfade. An empty list purges any previously-cached set.
            var heroPaths = await cache.GetHeroImagePathsAsync(profile.Id, profile.HeroImageUrls);
            if (!profile.LocalHeroImagePaths.SequenceEqual(heroPaths))
            { profile.LocalHeroImagePaths = heroPaths; changed = true; }
        }
        catch (Exception ex)
        {
            // ModAssetCacheService catches its own HTTP/IO errors and
            // returns null; this branch is for anything truly unexpected.
            DiagnosticLog.Write($"EnsureModAssets '{profile.Id}': {ex.Message}");
            return;
        }

        // Bring the resolved assets to the screen. We may not be on the UI
        // thread (the await above hops off), so go through the dispatcher.
        if (changed)
            await Dispatcher.InvokeAsync(() => RepaintModAssets(profile));

        // --- Phase 2: background revalidation (replacement / deletion) -------
        // Conditional GETs (If-None-Match). 304 / offline error = no-op (cached
        // copy kept). A 200 means the image was REPLACED under the same name; a
        // 404/410 means the file was DELETED at the source while the manifest
        // (or a hardcoded built-in URL) still references it. For BOTH we drop the
        // in-memory bitmap memo (the on-disk path didn't change) before
        // repainting; for a deletion we also null the local path so the UI falls
        // back to the monogram/gradient. Never blocks the Phase-1 paint.
        try
        {
            bool revalidated = false;

            var icon = await cache.RevalidateIconAsync(profile.Id, profile.IconUrl);
            if (icon != RevalidateOutcome.Unchanged)
            {
                InvalidateTileImageCache(profile.LocalIconPath);
                if (icon == RevalidateOutcome.Removed) profile.LocalIconPath = null;
                revalidated = true;
            }

            var banner = await cache.RevalidateBannerAsync(profile.Id, profile.BannerUrl);
            if (banner != RevalidateOutcome.Unchanged)
            {
                InvalidateTileImageCache(profile.LocalBannerPath);
                if (banner == RevalidateOutcome.Removed) profile.LocalBannerPath = null;
                revalidated = true;
            }

            var hero = await cache.RevalidateHeroAsync(profile.Id, profile.HeroImageUrl);
            if (hero != RevalidateOutcome.Unchanged)
            {
                InvalidateTileImageCache(profile.LocalHeroImagePath);
                ForgetHeroBrush();
                if (hero == RevalidateOutcome.Removed) profile.LocalHeroImagePath = null;
                revalidated = true;
            }

            // Rotating heroes — a replacement (200) re-decodes on the next repaint
            // (BuildHeroFillBrush ignores WPF's cache); a deletion (404) purged the
            // file, so drop the now-missing paths from the rotation list.
            if (profile.HeroImageUrls.Count > 0
                && await cache.RevalidateHeroesAsync(profile.Id, profile.HeroImageUrls))
            {
                foreach (var p in profile.LocalHeroImagePaths) InvalidateTileImageCache(p);
                ForgetHeroBrush();
                profile.LocalHeroImagePaths =
                    profile.LocalHeroImagePaths.Where(System.IO.File.Exists).ToList();
                revalidated = true;
            }

            if (revalidated)
                await Dispatcher.InvokeAsync(() => RepaintModAssets(profile));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"EnsureModAssets revalidate '{profile.Id}': {ex.Message}");
        }
    }

    /// <summary>
    /// Re-renders the surfaces that show a mod's icon/banner/hero after an
    /// asset lands or changes. Must run on the UI thread. Refreshing the cards
    /// repaints the Workshop (when it is on screen); the active banner only needs a
    /// refresh when the affected mod is the active one.
    /// </summary>
    /// <summary>True while a coalesced card rebuild is already queued — see below.</summary>
    private bool _modCardsRepaintQueued;

    /// <summary>
    /// Asks for ONE card rebuild, whoever asks and however often.
    ///
    /// <para>Every rebuild costs about 600 ms on the UI thread — roughly 400 for the card strip and
    /// 200 for the Workshop list — so the number of them is what the user feels, not any single
    /// one. Callers that merely need the strip to catch up (a catalog refresh, an icon arriving)
    /// come through here; only a caller that must repaint before it returns calls
    /// <see cref="RefreshModCards"/> directly.</para>
    /// </summary>
    private void QueueModCardsRefresh()
    {
        if (_modCardsRepaintQueued) return;
        _modCardsRepaintQueued = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            _modCardsRepaintQueued = false;
            DiagnosticLog.Time("RefreshModCards (coalesced)", RefreshModCards);
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Brings one mod's freshly-resolved images to the screen.
    ///
    /// <para><b>The card rebuild is COALESCED, and that is the whole point of this method.</b>
    /// <see cref="RefreshModCards"/> rebuilds EVERY card, and <see cref="EnsureModAssetsAsync"/>
    /// calls this once per mod — so the pair was quadratic: every mod whose icon resolved rebuilt
    /// the entire list again. Measured at startup with six mods: ten rebuilds of 390-813 ms each,
    /// about 4.6 seconds of a blocked UI thread, which is what "everything is drawn but nothing
    /// responds" turned out to be. The work was never the image decode — those measure 0-16 ms.</para>
    ///
    /// <para>Queued at <see cref="DispatcherPriority.Background"/> so input and rendering go first:
    /// an icon appearing a beat later is invisible, a frozen window is not.</para>
    /// </summary>
    private void RepaintModAssets(ModProfile profile)
    {
        QueueModCardsRefresh();

        // The active mod's hero/banner is a single surface, not a list, so it is cheap and stays
        // immediate — the dashboard is what the user is looking at.
        if (string.Equals(_updateService.Profile.Id, profile.Id, StringComparison.OrdinalIgnoreCase))
            RefreshActiveModBanner();
    }

    /// <summary>Ordinal-insensitive path compare treating null and "" as equal.</summary>
    private static bool PathEquals(string? a, string? b)
        => string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Startup migration for the disk-cache policy: deletes the mod-asset
    /// files of every registry mod that is NOT cache-eligible
    /// (<see cref="ShouldCacheAssetsToDisk"/>) — older builds cached images
    /// for every Workshop card ever rendered. This does NOT violate the
    /// cache's offline-safe rule (never delete on a NETWORK error): it's a
    /// deterministic policy decision with no network involved, and installed/
    /// active mods are excluded by the gate. Orphaned ids that already left
    /// the catalog are ModRegistry.ApplyMerged's ClearVanishedAssets' job —
    /// no file-name parsing here.
    ///
    /// <para>The UI-owned state the gate reads is SNAPSHOTTED on the UI thread; the disk
    /// probes run on a worker. They used to run here, on the UI thread, while the launcher
    /// started — one install probe per mod in the catalog, each looking inside every AoE3
    /// install on every fixed drive.</para>
    /// </summary>
    private async Task PurgeNonEligibleModAssetsAsync()
    {
        List<ModProfile> toPurge;
        try
        {
            var activeId = _updateService.Profile.Id;
            var facts = ModRegistry.All
                .Where(p => !string.IsNullOrEmpty(p.Id))
                .Select(p =>
                {
                    var isActive = string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase);
                    var keep = isActive
                               || string.Equals(p.Id, _operatingModId, StringComparison.OrdinalIgnoreCase);
                    bool? cached = _checkResultCache.TryGetValue(p.Id, out var c) ? c.IsValidInstall : null;
                    var path = isActive ? _updateService.InstallPath : _config.GetState(p.Id).InstallPath;
                    return (Profile: p, Keep: keep, Cached: cached, Path: path);
                })
                .ToList();
            toPurge = await Task.Run(() => facts
                .Where(f => !f.Keep && !(f.Cached ?? InstalledOnDisk(f.Profile, f.Path)))
                .Select(f => f.Profile)
                .ToList());
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Asset-cache migration sweep skipped: {ex.Message}");
            return;
        }
        if (toPurge.Count == 0) return;

        await Task.Run(() =>
        {
            var cache = new ModAssetCacheService();
            foreach (var p in toPurge)
            {
                try { cache.Clear(p.Id); }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"Asset-cache migration purge '{p.Id}': {ex.Message}");
                }
            }
        });

        // Drop the now-dangling local paths so the resolvers fall straight to
        // the catalog URLs instead of File.Exists-probing deleted files.
        foreach (var p in toPurge)
        {
            p.LocalIconPath = null;
            p.LocalBannerPath = null;
            p.LocalHeroImagePath = null;
            p.LocalHeroImagePaths = new List<string>();
            p.LocalScreenshotPaths = new List<string>();
        }
        DiagnosticLog.Write(
            $"Asset-cache migration: purged cached images of {toPurge.Count} non-eligible mod(s).");
    }

    /// <summary>
    /// Lazily downloads a mod's gallery screenshots (only when its detail panel
    /// is opened — they're not needed for the card grid) and re-renders the
    /// gallery once they land. Separate from <see cref="EnsureModAssetsAsync"/>
    /// (its own per-session guard) so it never blocks the icon/banner fetch and
    /// isn't run eagerly for every card. Best-effort: failures are swallowed.
    /// </summary>
    private async Task EnsureScreenshotsAsync(ModProfile profile)
    {
        if (string.IsNullOrEmpty(profile.Id)) return;
        // Disk-cache gate — INSTALLED mods only (stricter than the icon/banner
        // gate: screenshots are the heavy role, up to 8×5 MB, and a merely
        // ACTIVE-but-not-installed mod doesn't need them offline). Placed
        // before the session guard so a mod installed later this session still
        // gets its fetch. Non-installed detail panels paint the gallery live
        // from the catalog URLs (ModProfile.ResolveScreenshotSources).
        if (!IsProfileInstalledLocally(profile)) return;
        // No early-return on an empty set: an emptied gallery still needs the
        // call so GetScreenshotPathsAsync purges the now-orphaned shot files.
        if (!_screenshotFetchAttempted.Add(profile.Id)) return;

        var cache = new ModAssetCacheService();

        // Phase 1: resolve the current set from disk (purges surplus shots if
        // the gallery shrank; an empty/absent url list purges them all).
        List<string> paths;
        try
        {
            paths = await cache.GetScreenshotPathsAsync(profile.Id, profile.ScreenshotUrls);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"EnsureScreenshots '{profile.Id}': {ex.Message}");
            return;
        }
        profile.LocalScreenshotPaths = paths;
        await Dispatcher.InvokeAsync(() => RepaintGalleries(profile));

        // Phase 2: background revalidation — refresh the strip if any shot was
        // replaced (same name, new bytes — TryLoadBitmap now ignores WPF's
        // per-URI cache so RefreshGallery re-decodes from disk) or removed (404:
        // file deleted at the source). A removed shot was purged from disk, so
        // drop it from the path list by an existence filter before repainting.
        try
        {
            if (await cache.RevalidateScreenshotsAsync(profile.Id, profile.ScreenshotUrls))
            {
                profile.LocalScreenshotPaths =
                    profile.LocalScreenshotPaths.Where(System.IO.File.Exists).ToList();
                await Dispatcher.InvokeAsync(() => RepaintGalleries(profile));
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"EnsureScreenshots revalidate '{profile.Id}': {ex.Message}");
        }
    }

    /// <summary>
    /// The cached shots landed: the Library's strip is the one on screen, so it is the one that has
    /// to follow — it used to wait for some unrelated refresh while only the hidden Workshop panel
    /// was told. Each is a no-op unless this profile is still the one shown.
    /// </summary>
    private void RepaintGalleries(ModProfile profile)
    {
        ModsBrowserView.RefreshGallery(profile);
        if (_updateService?.Profile.Id == profile.Id) RefreshLibrary();
    }

    /// <summary>
    /// Paints the active tab's underline + brighter foreground; the others
    /// fade out. Driven from <see cref="ApplyLanguage"/> on language change
    /// and from the tab handlers on click.
    /// </summary>
    private void RefreshTabsHighlight()
    {
        var profile = _updateService.Profile;
        var accent = SafeBrush(profile.AccentColor, "#c8102e");
        var dim = Brush("#888");
        var transparent = System.Windows.Media.Brushes.Transparent;

        void Paint(System.Windows.Controls.Button btn, bool active)
        {
            btn.Foreground = active ? Brush("#fff") : dim;
            // The tab template's Border (named "border") owns the underline.
            // Walk the visual tree to grab it; do nothing if the template
            // hasn't applied yet (first frame race).
            if (btn.Template?.FindName("border", btn) is System.Windows.Controls.Border b)
                b.BorderBrush = active ? accent : transparent;
        }

        Paint(MainTabsControl.TabNoticias, _activeTab == ContentTab.Noticias);
        Paint(MainTabsControl.TabChangelog, _activeTab == ContentTab.Changelog);
        Paint(MainTabsControl.TabAyuda, _activeTab == ContentTab.Ayuda);
    }

    private enum ContentTab { Noticias, Changelog, Ayuda }
    private ContentTab _activeTab = ContentTab.Noticias;

    // ------------------------------------------------------------------------
    // Top-level tabs (Play / Mods / Multiplayer / News / Settings). Active
    // tab toggles which view Grid is Visible. Play wraps the original layout
    // so the existing flow is unchanged when the user lands there.
    // ------------------------------------------------------------------------

    private enum TopTab { Play, Mods, Multiplayer, Settings }
    private TopTab _activeTopTab = TopTab.Play;

    private void TopTabPlay_Click(object sender, RoutedEventArgs e) => ChooseTopTab(TopTab.Play);
    private void TopTabMods_Click(object sender, RoutedEventArgs e) => ChooseTopTab(TopTab.Mods);
    private void TopTabMultiplayer_Click(object sender, RoutedEventArgs e) => ChooseTopTab(TopTab.Multiplayer);

    /// <summary>A tab chosen by hand: the way back through the links ends here.</summary>
    private void ChooseTopTab(TopTab tab)
    {
        MultiplayerView.Trail.Forget();
        SwitchTopTab(tab);
    }

    /// <summary>Show the fabricated tournament brackets — the Settings → Developer entry point.
    ///
    /// <para>The other way in is <c>--demo-tournaments</c>, which only works when no launcher is
    /// running: the single-instance mutex ends a second process before its window exists. Two
    /// doors, one room, for exactly the reason <see cref="PreviewNotificationToasts"/> has two.
    /// </para></summary>
    public void ShowTournamentDemo()
    {
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.ShowDemoTournaments();
    }

    /// <summary>Fill the Statistics subtab with sample community figures and show it. Reached
    /// from Settings, which is the path that works with a launcher already open.</summary>
    public void ShowStatsDemo()
    {
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.ShowDemoStats();
    }

    /// <summary>Open the room window on a fabricated room. Reached from Settings, which is the
    /// path that works with a launcher already open.</summary>
    public void ShowRoomDemo()
    {
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.ShowDemoRoom();
    }

    /// <summary>The Rooms page with sample rooms (design 86). Reached from Settings.</summary>
    public void ShowRoomsDemo()
    {
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.ShowDemoRooms();
    }

    /// <summary>
    /// One scene of the RATING PREVIEW (design handoff 55) — the ranking, placement, a sample
    /// profile, both rooms, the team countdown, the result cards, the History, the monthly
    /// highlights or a refund — drawn by the real code from <c>EloDemoData</c>.
    ///
    /// <para>Reached from Settings → Developer (which stays open, so one scene after another can
    /// be looked at) and from <c>--demo-elo=&lt;scene&gt;</c>. Saves nothing and asks the server
    /// for nothing; it lasts until the launcher restarts, like its siblings.</para>
    /// </summary>
    public void ShowEloDemo(string? scene = null)
    {
        // In front of Settings, which stays open behind it so the next scene is one click away.
        BringToForeground();
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.ShowDemoElo(scene);
    }

    /// <summary>
    /// Opens a mod-supplied url (its <c>OfficialWebsite</c> or one of its
    /// community <c>Links</c>) in the user's default browser. The string comes
    /// from the catalog — or from a hard-coded built-in profile, which never
    /// passes through the catalog CI — so it goes through <see cref="SafeUrl"/>
    /// rather than straight to the shell.
    /// </summary>
    private void ModsBrowserView_OpenWebsiteRequested(object? sender, string url)
        => SafeUrl.TryOpen(url);

    /// <summary>
    /// Refresh the community catalog and repaint the browser. Forwards to
    /// the existing periodic refresh path so we don't duplicate fetch /
    /// merge logic — the browser just rebuilds against the new
    /// <c>ModRegistry.All</c> snapshot afterwards.
    /// </summary>
    private async void ModsBrowserView_RefreshCatalogRequested(object? sender, EventArgs e)
    {
        try
        {
            // Manual "Actualizar" = a deliberate, immediate refresh: FORCE the
            // catalog re-fetch (skip the 24h TTL) and revalidate every mod's
            // images, so the user sees catalog edits right away.
            await RefreshCatalogAsync(force: true);
            await RevalidateVisibleAssetsAsync(activeOnly: false);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Browser RefreshCatalog failed: {ex.Message}");
        }
        finally
        {
            RefreshModsBrowser();
        }
    }

    /// <summary>
    /// Stops reading a local manifest. Removes the PATH from the config only — the file
    /// stays exactly where it is, which is why this is safe to offer next to a mod the
    /// user may still be working on.
    /// </summary>
    private void RemoveLocalMod(ModProfile profile)
    {
        if (profile == null || string.IsNullOrEmpty(profile.LocalManifestPath)) return;

        _config.LocalCatalogModPaths.RemoveAll(p =>
            string.Equals(p, profile.LocalManifestPath, StringComparison.OrdinalIgnoreCase));
        _config.Save();
        ModRegistry.SetLocalModPaths(_config.LocalCatalogModPaths);
        DiagnosticLog.Write($"Removed local mod '{profile.Id}' ({profile.LocalManifestPath}).");
        _ = RefreshCatalogAsync(force: true);
    }

    /// <summary>
    /// Workshop "Add to my mods" click — adds the profile id to the
    /// user's personal collection in <see cref="LauncherConfig.UserModIds"/>,
    /// persists, and re-renders the browser so the row's button flips
    /// to "Remove from my mods". The mod immediately becomes available
    /// in the Dashboard's MODS popup; actual install still happens
    /// from the Dashboard when the user picks it (PLAY → INSTALL).
    /// </summary>
    private void ModsBrowserView_AddToCollectionRequested(object? sender, ModProfile profile)
    {
        if (profile == null) return;
        _config.AddUserMod(profile.Id);
        PersistConfigInBackground();
        RefreshModsBrowser();
    }

    /// <summary>
    /// "See in Library" — takes the user from the Workshop to the dashboard with this
    /// mod active, which is where installing and playing actually happen.
    ///
    /// <para>This is the bridge that was missing. Adding a mod left the Workshop with no
    /// enabled action, so a user who pressed "Add to my mods" expecting an install had
    /// nowhere to go and reported the mod as impossible to install. Nothing is installed
    /// here — the dashboard's own CTA does that, already reading INSTALL for a mod that
    /// isn't on disk.</para>
    ///
    /// <para>Same shape as <see cref="NavigateToNotification"/>: only switch profiles
    /// when the target isn't already active, because <see cref="LoadModProfile"/> rebuilds
    /// <c>_updateService</c> and re-runs detection.</para>
    /// </summary>
    private void ModsBrowserView_OpenInLibraryRequested(object? sender, ModProfile profile)
    {
        if (profile == null) return;

        if (!string.Equals(profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
            LoadModProfile(profile);

        SwitchTopTab(TopTab.Play);
    }

    /// <summary>
    /// Workshop "Remove from my mods" click — drops the profile id
    /// from <see cref="LauncherConfig.UserModIds"/>. The mod stops
    /// appearing in the Dashboard's MODS popup. Built-in profiles
    /// can't be removed (the Workshop renders them as a disabled
    /// "Built-in" pill and never raises this event), but
    /// LauncherConfig.RemoveUserMod no-ops on built-ins anyway as
    /// a defensive backstop.
    ///
    /// Confirmed first, but ONLY when the mod is actually installed. The
    /// removal is cheap and fully reversible either way — no file is deleted
    /// and the per-mod state survives, so re-adding restores the install — and
    /// for a mod that was never installed there is genuinely nothing at stake,
    /// so a prompt there would be pure friction. Worse than useless, actually:
    /// confirming something harmless over and over is what teaches people to
    /// click through the prompt that does matter.
    ///
    /// It matters when the mod IS installed, because the consequence is
    /// invisible: the mod disappears from the MODS popup while its multi-GB
    /// folder stays on disk, which reads as an uninstall. The dialog is where
    /// that gets said, and it's the single gate for BOTH entry points (the
    /// per-row toggle and the detail panel raise this same event).
    /// </summary>
    private void ModsBrowserView_RemoveFromCollectionRequested(object? sender, ModProfile profile)
    {
        if (profile == null) return;

        if (IsProfileInstalledLocally(profile))
        {
            var dialog = new RemoveFromCollectionDialog(
                profile.DisplayName, ResolveDisplayInstallPath(profile), profile)
            {
                Owner = this,
            };
            if (dialog.ShowDialog() != true) return;
        }

        _config.RemoveUserMod(profile.Id);
        PersistConfigInBackground();
        RefreshModsBrowser();
    }

    /// <summary>
    /// Best-effort install folder for display only. Mirrors
    /// <see cref="IsProfileInstalledLocally"/>'s resolution order (active
    /// service first, then the saved per-mod path, then the disk probe) so the
    /// path shown can't contradict the "installed" badge that put it there.
    /// </summary>
    private string? ResolveDisplayInstallPath(ModProfile profile)
    {
        bool isActive = string.Equals(
            profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase);
        if (isActive && !string.IsNullOrEmpty(_updateService.InstallPath))
            return _updateService.InstallPath;

        var saved = _config.GetState(profile.Id).InstallPath;
        if (!string.IsNullOrEmpty(saved)) return saved;

        var probed = ResolveProbedInstallPath(profile);
        return string.IsNullOrEmpty(probed) ? null : probed;
    }

    /// <summary>
    /// Fire-and-forget config save. Used by Workshop add/remove so
    /// the UI thread doesn't block on disk I/O for what feels like
    /// an instant button click. Worst case (process kill mid-write)
    /// is a single lost add/remove on the next launch — acceptable,
    /// matches the same trade-off LoadModProfile makes for the
    /// active-mod-id write.
    /// </summary>
    private void PersistConfigInBackground()
    {
        _ = Task.Run(() =>
        {
            try { _config.Save(); }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Async config save failed: {ex.Message}");
            }
        });
    }

    // Single-instance reference for the non-modal Mod Properties
    // dialog. Same rationale as _launcherSettingsDialog: Show() (vs
    // ShowDialog()) lets the user interact with the main window while
    // Properties is open, but we have to guard against duplicates. If
    // the user clicks the gear on a different mod while one is open,
    // we close the existing one first so they don't end up with stale
    // Properties for a mod they've moved away from.
    private ModPropertiesDialog? _modPropertiesDialog;

    // Single-instance reference for the dashboard MODS switcher popup. This is
    // what makes the MODS button a RELIABLE toggle — the same field-based model
    // the gear uses (_modPropertiesDialog above). It replaced the fragile
    // ChromePopups.ConsumeToggleOff 300 ms timing trick, which assumed the
    // popup's Closed fired before the opener's Click and failed at runtime
    // ("solo se vuelve a abrir"). See DashboardChangeModButton_Click.
    private System.Windows.Controls.Primitives.Popup? _modSwitchPopup;

    // The account menu, same field-based toggle and for the same reason. Third
    // consumer of that model after the MODS switcher and the room-roster peek.
    private System.Windows.Controls.Primitives.Popup? _accountPopup;

    /// <summary>
    /// Opens the ModPropertiesDialog for a specific profile. For the
    /// active mod we reuse <c>_updateService</c> directly; for non-
    /// active mods we build a fresh UpdateService scoped to that
    /// profile so the dialog's "installed version" / install path /
    /// translation list resolve against the right mod's state.
    /// </summary>
    /// <summary>
    /// Which mods <paramref name="targetModId"/> can copy graphics, sound and hotkeys from.
    ///
    /// <para>Here rather than in either caller because the "is it installed" check is private to
    /// this window; the rules themselves live in <c>GameSettingsStore.CanImportFrom</c> so they
    /// stay testable. <b>One home on purpose</b> — it feeds both the settings page and the
    /// install dialog, and a second copy is how the two would come to disagree about who is
    /// eligible.</para>
    /// </summary>
    private List<ModProfile> BuildSettingsSources(string targetModId) => ModRegistry.All
        // The RESOLVED folder, not p.UserDataFolder: most mods never declare that field,
        // and reading it raw kept every one of them out of this list.
        .Where(p => Services.GameSettingsStore.CanImportFrom(
            p.Id, p.IsStockGame, Services.UserDataService.ResolveFolderName(p, _config),
            IsProfileInstalledLocally(p), targetModId))
        .Where(p => Services.GameSettingsStore.HasReadableProfile(p, _config))
        .OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    private void OpenModPropertiesDialog(ModProfile profile)
    {
        // If a Properties dialog is already open, close it before
        // opening the new one. We clear the field FIRST so the old
        // dialog's Closed handler (race guard below) sees a non-match
        // and skips clobbering the about-to-be-set new reference.
        if (_modPropertiesDialog != null)
        {
            var stale = _modPropertiesDialog;
            _modPropertiesDialog = null;
            stale.Close();
        }

        UpdateService service = string.Equals(
                profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase)
            ? _updateService
            : new UpdateService(_config, profile);

        // The cards the active mod already has; another mod's are read when its tab opens.
        var initialIndex = ReferenceEquals(service, _updateService)
            ? _cachedTranslationIndex
            : (_translationFetches.TryGetValue(profile.Id, out var known) ? known.Index : null);

        var dialog = new ModPropertiesDialog(
            profile,
            service,
            _config,
            initialIndex,
            // Existing 4 callbacks
            applyTranslation: e => ApplyTranslationAsync(e),
            revertToEnglish: () => RevertToEnglish(),
            openVerify: () => RaiseMenuClick(ActionPanelControl.MenuVerifyFiles),
            openRepair: () => RaiseMenuClick(ActionPanelControl.MenuRepairInstall),
            installAnotherCopy: () => { _ = InstallAsync(addNewSlot: true); },
            // 8 new callbacks — folded in from the old SETTINGS popup.
            // Each one wraps a RaiseMenuClick on the legacy
            // ActionPanelControl menu item so the actual flows
            // (path picker dialog, backup dialog, uninstall
            // confirmation, etc.) keep owning the logic.
            checkForUpdates: async () =>
            {
                // Real check (not a cache replay) — refreshes the main
                // window's PLAY/UPDATE button + cache, then hands the
                // cached result back so the dialog can show the outcome
                // inline instead of closing.
                InvalidateActiveModCheckCache();
                await CheckAsync();
                return _checkResultCache.TryGetValue(_updateService.Profile.Id, out var r) ? r : null;
            },
            openAoE3Folder: () => RaiseMenuClick(ActionPanelControl.MenuOpenAoE3Folder),
            changeAoE3Folder: () => RaiseMenuClick(ActionPanelControl.MenuSelectAoE3Folder),
            openUserDataFolder: () => RaiseMenuClick(ActionPanelControl.MenuOpenUserDataFolder),
            // Backup/restore return the localized result line so the dialog
            // can show it INLINE — the main-window status bar sits behind the
            // non-modal Properties window (same rationale as checkForUpdates).
            createBackup: CreateUserDataBackupCore,
            restoreBackup: RestoreUserDataCore,
            viewLogs: () => RaiseMenuClick(ActionPanelControl.MenuViewLogs),
            shareDiagnostics: () => _ = ShareDiagnosticsAsync(),
            // Over the Properties window, which stays open (it used to close itself first).
            uninstall: () => _ = UninstallActiveAsync(_modPropertiesDialog),
            refreshTranslations: () => TranslationIndexForDialogAsync(service, force: true),
            // Opening the Language tab re-reads the sources when the last look is stale, so a
            // followed translator's new version shows up without anyone pressing Refresh.
            refreshTranslationsIfStale: () => TranslationIndexForDialogAsync(service, force: false),
            listTranslationSources: () => BuildTranslationSourceRows(service),
            addTranslationSource: input => AddTranslationSourceAsync(input, service),
            removeTranslationSource: key => RemoveTranslationSourceAsync(key, service),
            // Pin/unpin "stay on this version" — re-apply the cached check result
            // so the PLAY/UPDATE button + status reflect the new policy instantly,
            // with no network round-trip.
            onUpdatePolicyChanged: () =>
            {
                if (_checkResultCache.TryGetValue(_updateService.Profile.Id, out var r))
                    ApplyCheckResult(r);
            },
            // Fase 1 — version picker (GitHubReleases only): list the repo's
            // releases, and install a chosen one through the shared update path.
            // What we already know, WITHOUT forcing a check - so the dialog can paint its
            // update-state panel the moment it opens instead of guessing.
            lastCheckResult: () =>
                _checkResultCache.TryGetValue(profile.Id, out var cached) ? cached : null,
            listVersions: () => ListGitHubVersionsAsync(),
            installVersion: tag => InstallGitHubVersionAsync(tag),
            // Multi-install management (the "Manage installs" section).
            switchInstall: async id =>
            {
                await SwitchActiveInstallAsync(id);
                // Pass the FRESH service: SwitchActiveInstallAsync swapped
                // _updateService for a new instance bound to the now-active copy.
                // The dialog must re-point at it AND rebuild the LANGUAGE tab, or
                // translation compat stays computed against the previous copy's
                // version until the dialog is reopened.
                _modPropertiesDialog?.OnActiveInstallSwitched(_updateService);
            },
            removeInstall: id =>
            {
                var st = _config.GetActiveState();
                if (st.RemoveInstall(id))
                {
                    _config.Save();
                    RefreshActiveModBanner();
                    _modPropertiesDialog?.RefreshData();
                }
            },
            uninstallCopy: id => UninstallCopyAsync(profile, id, _modPropertiesDialog),
            addExistingFolder: () => AddExistingCopy(),
            searchInstall: () => _ = SearchInstallAsync(_updateService.Profile),
            listSettingsSources: () => BuildSettingsSources(profile.Id));
        dialog.InstallOffered = () => RepairInstallAsync(asUpdate: true);
        // NO Owner on purpose: an owned window with ShowInTaskbar=True minimizes
        // its owner when closed (the "closing properties minimizes the launcher"
        // bug). Independent top-level window like LobbyWindow; Activate() on open.
        _modPropertiesDialog = dialog;

        // Closed (fires for the ✕ button, Esc, and Alt+F4) is the
        // single rendezvous point for post-dialog refresh. Captures
        // `profile` and `dialog` so they survive the long-lived
        // closure on the dialog reference.
        dialog.Closed += (_, _) =>
        {
            // Race guard: if a new dialog was opened (e.g. user clicked
            // a different mod's gear while this one was still closing),
            // don't clobber that new reference.
            if (ReferenceEquals(_modPropertiesDialog, dialog))
                _modPropertiesDialog = null;

            // Repaint the dashboard chrome in case the language was
            // changed inside Properties — same condition as the old
            // post-ShowDialog block.
            if (string.Equals(profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
            {
                RefreshIdlePanel();
                RefreshActiveModBanner();
            }
        };

        dialog.Show();
        dialog.Activate(); // ownerless → ensure it comes to front on first open
    }

    /// <summary>
    /// Opens the v0.9 "Publish my mod" wizard. Step navigation lives in
    /// the dialog; the form fields, JSON generation and PR-open action
    /// land in commit 8. Localised step titles / hints come from
    /// <see cref="ConfigurePublishWizardStrings"/>.
    /// </summary>
    private void ModsBrowserView_PublishRequested(object? sender, EventArgs e)
    {
        var dlg = new PublishModDialog { Owner = this };
        ConfigurePublishWizardStrings(dlg);
        dlg.ShowDialog();
    }

    /// <summary>
    /// Pushes the current launcher locale into the wizard's button labels
    /// and step copy. Kept separate from the dialog constructor so the
    /// dialog itself stays string-source-agnostic (no <c>Strings.Get</c>
    /// dependency leaks into a reusable dialog).
    /// </summary>
    private static void ConfigurePublishWizardStrings(PublishModDialog dlg)
    {
        dlg.HeaderTitleText = Strings.Get("PublishWizardTitle");
        dlg.CancelLabel = Strings.Get("PublishWizardCancel");
        dlg.BackLabel = Strings.Get("PublishWizardBack");
        dlg.NextLabel = Strings.Get("PublishWizardNext");
        dlg.StepIndicatorFormat = Strings.Get("PublishWizardStepFormat");
        dlg.SetStepTitle(1, Strings.Get("PublishWizardStep1Title"));
        dlg.SetStepHint(1, Strings.Get("PublishWizardStep1Hint"));
        dlg.SetStepTitle(2, Strings.Get("PublishWizardStep2Title"));
        dlg.SetStepHint(2, Strings.Get("PublishWizardStep2Hint"));
        dlg.SetStepTitle(3, Strings.Get("PublishWizardStep3Title"));
        dlg.SetStepHint(3, Strings.Get("PublishWizardStep3Hint"));
        dlg.SetStepTitle(4, Strings.Get("PublishWizardStep4Title"));
        dlg.SetStepHint(4, Strings.Get("PublishWizardStep4Hint"));
        dlg.SetStepTitle(5, Strings.Get("PublishWizardStep5Title"));
        dlg.SetStepHint(5, Strings.Get("PublishWizardStep5Hint"));
        dlg.SetStepTitle(6, Strings.Get("PublishWizardStep6Title"));
        dlg.SetStepHint(6, Strings.Get("PublishWizardStep6Hint"));

        // Field labels + hints. Kept as one explicit block so adding a new
        // language is a checklist exercise — every visible string is
        // assigned exactly once.
        dlg.LblIdText = Strings.Get("PublishFieldId");
        dlg.HintIdText = Strings.Get("PublishFieldIdHint");
        dlg.LblDisplayNameText = Strings.Get("PublishFieldDisplayName");
        dlg.HintDisplayNameText = Strings.Get("PublishFieldDisplayNameHint");
        dlg.LblAuthorText = Strings.Get("PublishFieldAuthor");
        dlg.HintAuthorText = Strings.Get("PublishFieldAuthorHint");
        dlg.LblSubtitleText = Strings.Get("PublishFieldSubtitle");
        dlg.HintSubtitleText = Strings.Get("PublishFieldSubtitleHint");
        dlg.LblAccentText = Strings.Get("PublishFieldAccent");
        dlg.HintAccentText = Strings.Get("PublishFieldAccentHint");
        dlg.LblIconText = Strings.Get("PublishFieldIcon");
        dlg.HintIconText = Strings.Get("PublishFieldIconHint");
        dlg.LblBannerText = Strings.Get("PublishFieldBanner");
        dlg.HintBannerText = Strings.Get("PublishFieldBannerHint");
        dlg.HintInstallTypeText = Strings.Get("PublishFieldInstallTypeHint");
        dlg.InstallOptUhcText = Strings.Get("PublishInstallOptUhc");
        dlg.InstallOptAdditiveText = Strings.Get("PublishInstallOptAdditive");
        dlg.InstallOptReplaceText = Strings.Get("PublishInstallOptReplace");
        dlg.LblDefaultFolderText = Strings.Get("PublishFieldDefaultFolder");
        dlg.HintDefaultFolderText = Strings.Get("PublishFieldDefaultFolderHint");
        dlg.LblProbeFileText = Strings.Get("PublishFieldProbeFile");
        dlg.HintProbeFileText = Strings.Get("PublishFieldProbeFileHint");
        dlg.LblExecutableText = Strings.Get("PublishFieldExecutable");
        dlg.HintExecutableText = Strings.Get("PublishFieldExecutableHint");
        dlg.LblArgumentsText = Strings.Get("PublishFieldArguments");
        dlg.HintArgumentsText = Strings.Get("PublishFieldArgumentsHint");
        dlg.LblMechanismText = Strings.Get("PublishFieldMechanism");
        dlg.HintMechanismText = Strings.Get("PublishFieldMechanismHint");
        dlg.LblWolUpdateInfoUrlText = Strings.Get("PublishFieldWolUpdateInfoUrl");
        dlg.HintWolUpdateInfoUrlText = Strings.Get("PublishFieldWolUpdateInfoUrlHint");
        dlg.LblSourceRepoText = Strings.Get("PublishFieldSourceRepo");
        dlg.HintSourceRepoText = Strings.Get("PublishFieldSourceRepoHint");
        dlg.LblApprovedTagText = Strings.Get("PublishFieldApprovedTag");
        dlg.HintApprovedTagText = Strings.Get("PublishFieldApprovedTagHint");
        dlg.LblDescriptionEnText = Strings.Get("PublishFieldDescriptionEn");
        dlg.HintDescriptionText = Strings.Get("PublishFieldDescriptionHint");
        dlg.LblDescriptionEsText = Strings.Get("PublishFieldDescriptionEs");
        dlg.LblWebsiteText = Strings.Get("PublishFieldWebsite");
        dlg.HintWebsiteText = Strings.Get("PublishFieldWebsiteHint");
        dlg.LblLinksText = Strings.Get("PublishFieldLinks");
        dlg.HintLinksText = Strings.Get("PublishFieldLinksHint");
        dlg.CopyJsonLabel = Strings.Get("PublishCopyJson");
        dlg.OpenPrLabel = Strings.Get("PublishOpenPr");
        dlg.IntroBodyText = Strings.Get("PublishWizardIntro");
        dlg.ImagesUploadNoteText = Strings.Get("PublishImagesUploadNote");
        dlg.NextStepsTitleText = Strings.Get("PublishNextStepsTitle");
        dlg.ErrorIdInvalid = Strings.Get("PublishErrorId");
        dlg.ErrorDisplayNameRequired = Strings.Get("PublishErrorDisplayName");
        dlg.ErrorAccentInvalid = Strings.Get("PublishErrorAccent");
        dlg.ErrorIconInvalid = Strings.Get("PublishErrorIcon");
        dlg.ErrorBannerInvalid = Strings.Get("PublishErrorBanner");
        dlg.ErrorExecutableInvalid = Strings.Get("PublishErrorExecutable");
        dlg.ErrorWebsiteInvalid = Strings.Get("PublishErrorWebsite");

        dlg.GoTo(1);
    }

    /// <summary>
    /// Re-order the top nav bar's tab buttons left-to-right to match the
    /// user's saved <see cref="LauncherConfig.TopTabBarOrder"/>. Called once
    /// at startup (with <paramref name="switchToFirst"/>=true so the tab
    /// <see cref="LauncherConfig.TopTabOrder"/> names is the one that opens) and
    /// again whenever Launcher Settings changes the order (with false, so the
    /// bar re-orders but we DON'T yank them away from whatever tab they're on).
    ///
    /// Settings is NOT part of this set — it lives behind the gear menu,
    /// not in the nav bar — so it never appears in TopTabOrder.
    /// </summary>
    private void ApplyTopTabOrder(bool switchToFirst)
    {
        var order = _config.GetTopTabOrder();

        // id -> the button declared in XAML. The buttons stay alive via
        // their x:Name fields, so Clear()+re-Add just re-parents them in
        // the new order (no rebuild, no lost event wiring).
        var byId = new System.Collections.Generic.Dictionary<string, UIElement>(System.StringComparer.Ordinal)
        {
            ["library"] = TopTabPlay,
            ["workshop"] = TopTabMods,
            ["multiplayer"] = TopTabMultiplayer,
        };

        // Two settings, never one: TopTabBarOrder says where each tab sits (Settings › Interface
        // › "Tab order"), TopTabOrder only which one opens ("Tab on opening").
        TopTabBar.Children.Clear();
        foreach (var id in _config.GetTopTabBarOrder())
            if (byId.TryGetValue(id, out var btn))
                TopTabBar.Children.Add(btn);

        if (switchToFirst)
        {
            // First tab in the order = the one that opens on launch.
            SwitchTopTab(TabIdToTopTab(order.Length > 0 ? order[0] : "library"));
        }
        else
        {
            // Re-parenting cleared nothing about the active view; just
            // repaint the highlight so it still marks the current tab.
            RefreshTopTabHighlight();
        }
    }

    private static TopTab TabIdToTopTab(string id) => id switch
    {
        "workshop" => TopTab.Mods,
        "multiplayer" => TopTab.Multiplayer,
        _ => TopTab.Play, // "library" and any unexpected fallback
    };

    /// <summary>
    /// Handle a Discord "Join" deep link (<c>wol-launcher://join/&lt;id&gt;</c>):
    /// navigate to Multiplayer → Rooms and auto-join the room. The MP tab owns all
    /// the gates (sign-in, mod installed, password, room-not-found). Called from the
    /// Loaded drain (cold start) and the App.JoinRequested pipe forward (running).
    /// </summary>
    private async Task HandleJoinDeepLink(string lobbyId)
    {
        try
        {
            SwitchTopTab(TopTab.Multiplayer);
            await MultiplayerView.JoinByLobbyIdAsync(lobbyId);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"DeepLink: HandleJoinDeepLink failed: {ex.Message}");
        }
    }

    private void SwitchTopTab(TopTab tab)
    {
        // The Workshop is inside the Library (design 68a).
        if (tab == TopTab.Mods) tab = TopTab.Play;
        if (IsVisible) ScreenTrace.Clicked();
        if (IsLoaded && tab != _activeTopTab)
        {
            if (TopTabButton(_activeTopTab) is { } left && TopTabButton(tab) is { } arrived) Controls.TabMotion.Slide(left, arrived);
            Controls.TabMotion.Reveal(PageVeil);
        }
        _activeTopTab = tab;
        LibraryBackdrop.Visibility = tab == TopTab.Play ? Visibility.Visible : Visibility.Collapsed;
        // The mod's colour on the bar belongs to the Library (design 68a); every other tab wears
        // the plain glass bar every other window has.
        MainTitleBar.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, tab == TopTab.Play ? "ModTitleBar" : GlassTheme.TitleBarKey);
        // The same rule for the tab underline: the mod's colour in the Library, blue elsewhere.
        var underline = tab == TopTab.Play ? "ModAccent" : "MpAction";
        foreach (var button in new[] { TopTabPlay, TopTabMods, TopTabMultiplayer })
            button.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, underline);
        UpdateTournamentBackdrop();
        PlayView.Visibility = tab == TopTab.Play ? Visibility.Visible : Visibility.Collapsed;
        // Coming back to the Library at the SAME size it had before it was hidden raises no
        // SizeChanged, so a list that was never drawn (the launcher opened on another tab and every
        // refresh since found the page hidden) stayed EMPTY until a resize. Here, on the user's own
        // switch and never at startup (the Loaded handler lays it out): an IsVisibleChanged hook
        // also ran for the instant the Library shows while a launcher opens elsewhere, ~0.7 s of
        // CPU for a page nobody saw (measured, A/B).
        if (tab == TopTab.Play && IsLoaded && !_libraryRailEverDrawn)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyLibraryLayout));
        if (tab == TopTab.Play) AskLibraryBoxes();
        ModsBrowserView.Visibility = tab == TopTab.Mods ? Visibility.Visible : Visibility.Collapsed;
        MultiplayerView.Visibility = tab == TopTab.Multiplayer ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tab == TopTab.Settings ? Visibility.Visible : Visibility.Collapsed;
        // Landing on Multiplayer clears the "new room" dot on its nav tab (the
        // finer Rooms-subtab dot clears when the user actually opens that subtab).
        if (tab == TopTab.Multiplayer) SetMultiplayerTabDot(false);
        else RefreshMultiplayerTabCount();
        RefreshTopTabHighlight();
        ScreenTrace.TopTab(tab.ToString());
    }

    private System.Windows.Controls.Button? TopTabButton(TopTab tab) => tab switch
    {
        TopTab.Play => TopTabPlay,
        TopTab.Multiplayer => TopTabMultiplayer,
        _ => null,
    };

    /// <summary>
    /// Toggles the small red "new room created" dot overlaid on the MULTIPLAYER
    /// nav tab. Room notifications no longer add a bell item — they surface as a
    /// Windows toast plus this dot (and the Rooms-subtab dot inside the tab).
    /// Set from <see cref="PollNewRoomsAsync"/> when a room appears while the user
    /// is on another top tab; cleared when they switch to Multiplayer.
    /// </summary>
    private void SetMultiplayerTabDot(bool on)
    {
        _newRoomCount = on ? _newRoomCount + 1 : 0;
        RefreshMultiplayerTabCount();
    }

    /// <summary>
    /// The one trace multiplayer leaves in the bar (design 70c): in how many tournaments it is the
    /// player's turn (design 155g), and without any, how many new rooms. One number, never their sum: it
    /// has to say one thing. Nothing while the tab is open, where the sub-tabs say it.
    /// </summary>
    internal void RefreshMultiplayerTabCount()
    {
        if (MultiplayerTabDot == null) return;
        var turns = MultiplayerView?.TournamentTurns ?? 0;
        var shown = MultiplayerCount(turns, _newRoomCount, _activeTopTab == TopTab.Multiplayer);
        MultiplayerTabCount.Text = Services.Multiplayer.MessagesView.Badge(shown);
        MultiplayerTabDot.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        TopTabMultiplayer.ToolTip = shown > 0 && turns > 0 ? TooltipHelper.Wrap(Controls.MultiplayerTab.TurnsText(turns)) : null;
    }

    internal static int MultiplayerCount(int turns, int newRooms, bool open) => open ? 0 : turns > 0 ? turns : newRooms;

    /// <summary>
    /// Marks the active sidebar nav button by toggling its Tag to
    /// <c>"active"</c>. The SidebarNavButton style's ControlTemplate
    /// triggers on Tag and paints the right rail accent + background +
    /// bold foreground; this method just sets the flag.
    /// (Pre-Fase 2: this used to manually paint Foreground + Border
    /// because the old horizontal top-tab style had no Tag trigger.)
    /// </summary>
    private void RefreshTopTabHighlight()
    {
        static void Paint(System.Windows.Controls.Button btn, bool active)
        {
            btn.Tag = active ? "active" : null;
        }

        Paint(TopTabPlay, _activeTopTab == TopTab.Play);
        Paint(TopTabMods, _activeTopTab == TopTab.Mods);
        Paint(TopTabMultiplayer, _activeTopTab == TopTab.Multiplayer);
        // TopTabSettings was removed from the sidebar (moved into
        // the brand menu). The TopTab.Settings enum value and the
        // SettingsView placeholder are still wired internally but
        // there's no sidebar button to paint as active anymore.
    }

    // ------------------------------------------------------------------
    // Dashboard WebView2 (Fase 5). The Dashboard tab now hosts a
    // Vite/Tailwind build of "Imperial Mod Manager" (Assets/Dashboard/).
    // We map that folder to a virtual https:// host so the HTML's
    // relative asset paths (./assets/index-xxx.css, .js) keep working
    // and Vite's hash-based caching survives. Fase 5b will add the
    // bidirectional JS ↔ C# bridge — for now the HTML just runs its
    // mock data.
    // ------------------------------------------------------------------

    // ROLLBACK: InitializeDashboardWebViewAsync removed along with the
    // DashboardWebView control and the Microsoft.Web.WebView2 package.
    // Kept stub-free (no method) since nothing calls it after we
    // dropped the constructor invocation too.

    // ROLLBACK: the entire Dashboard WebView ↔ C# bridge from Fase 5b
    // is gone (the WebView itself, and the JS bridge). What's below is
    // a stub that keeps the rest of this file compiling if anything
    // still references these names — but nothing should.
#if FALSE
    private void OnDashboardWebMessage(object? sender, object e)
    {
        string json;
        try { json = e.WebMessageAsJson; }
        catch { return; }

        Dispatcher.InvokeAsync(() =>
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (!root.TryGetProperty("action", out var actionProp)) return;
                var action = actionProp.GetString() ?? "";

                switch (action)
                {
                    case "ready":
                        // JS finished loading and is ready to receive
                        // the initial mod list + active mod snapshot.
                        PushModListToWebView();
                        PushActiveModToWebView();
                        PushPrimaryActionToWebView();
                        PushProgressIdleToWebView();
                        PushActiveTabToWebView();
                        break;

                    case "nav":
                        var tab = root.TryGetProperty("tab", out var t) ? t.GetString() : null;
                        HandleNavFromWeb(tab);
                        break;

                    case "play":
                        // Forward to the existing primary-action click flow.
                        InvokeButtonClick(ActionPanelControl?.PlayButton);
                        break;

                    case "modSettings":
                        // The hero gear opens the same per-mod More menu.
                        if (ActionPanelControl?.MoreButton?.ContextMenu is { } menu)
                        {
                            menu.PlacementTarget = ActionPanelControl.MoreButton;
                            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                            menu.IsOpen = true;
                        }
                        break;

                    case "selectMod":
                        var modId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                        if (!string.IsNullOrEmpty(modId))
                        {
                            var profile = ModRegistry.Find(modId);
                            if (profile != null) LoadModProfile(profile);
                        }
                        break;

                    default:
                        DiagnosticLog.Write($"Dashboard bridge: unknown action '{action}'");
                        break;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"OnDashboardWebMessage failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Sidebar nav from the web → swap the visible XAML overlay. The
    /// WebView itself never hides (otherwise the web sidebar would
    /// disappear with it), so the Dashboard tab simply means "no XAML
    /// overlay shown".
    /// </summary>
    private void HandleNavFromWeb(string? tab)
    {
        switch (tab)
        {
            case "dashboard":
                ModsBrowserView.Visibility = Visibility.Collapsed;
                MultiplayerView.Visibility = Visibility.Collapsed;
                SettingsView.Visibility = Visibility.Collapsed;
                _activeTopTab = TopTab.Play;
                break;
            case "catalog":
                ModsBrowserView.Visibility = Visibility.Visible;
                MultiplayerView.Visibility = Visibility.Collapsed;
                SettingsView.Visibility = Visibility.Collapsed;
                _activeTopTab = TopTab.Mods;
                break;
            case "multiplayer":
                ModsBrowserView.Visibility = Visibility.Collapsed;
                MultiplayerView.Visibility = Visibility.Visible;
                SettingsView.Visibility = Visibility.Collapsed;
                _activeTopTab = TopTab.Multiplayer;
                break;
            case "settings":
                ModsBrowserView.Visibility = Visibility.Collapsed;
                MultiplayerView.Visibility = Visibility.Collapsed;
                SettingsView.Visibility = Visibility.Visible;
                _activeTopTab = TopTab.Settings;
                break;
            case "support":
                OpenExternalUrl(string.IsNullOrEmpty(_config?.OfficialWebsite)
                    ? "https://aoe3wol.com/"
                    : _config.OfficialWebsite);
                break;
            case "wiki":
                OpenExternalUrl("https://aoe3wol.com/");
                break;
        }
        PushActiveTabToWebView();
    }

    /// <summary>
    /// Send a JSON message to the Dashboard JS. No-op if the WebView
    /// isn't ready yet — JS posts a "ready" message on load so we
    /// know when it's safe to push state.
    /// </summary>
    private async void SendToDashboard(object payload)
    {
        try
        {
            if (DashboardWebView?.CoreWebView2 == null) return;
            var json = System.Text.Json.JsonSerializer.Serialize(payload);
            await DashboardWebView.CoreWebView2.ExecuteScriptAsync(
                $"window.dispatchEvent(new MessageEvent('message', {{ data: {json} }}));");
            // Why dispatchEvent instead of PostWebMessageAsJsonAsync?
            // PostWebMessage routes to window.chrome.webview's listener
            // which we already use for JS→C#. To go C#→JS we synthesise
            // a native MessageEvent on `window` so the JS listener
            // (window.chrome.webview.addEventListener) receives it the
            // same way it receives postMessage data — symmetric API.
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"SendToDashboard failed: {ex.Message}");
        }
    }

    private void PushModListToWebView()
    {
        var lang = (_config?.Language ?? "en").ToLowerInvariant();
        var mods = ModRegistry.All.Select(p => new
        {
            id = p.Id,
            title = p.DisplayName,
            version = "",
            img = "",   // Fase 5c: bridge mod banner image as a data: URI
            desc = ResolveDescription(p, lang),
            updating = false,
            progress = 100,
        }).ToList();
        SendToDashboard(new { type = "modList", mods });
    }

    private void PushActiveModToWebView()
    {
        var p = _updateService?.Profile;
        if (p == null) return;
        var lang = (_config?.Language ?? "en").ToLowerInvariant();
        SendToDashboard(new
        {
            type = "modChanged",
            mod = new
            {
                id = p.Id,
                title = p.DisplayName,
                desc = ResolveDescription(p, lang),
                img = "",   // populated in Fase 5c
            },
        });
    }

    private void PushPrimaryActionToWebView()
    {
        var text = ActionPanelControl?.PlayButtonText?.Text ?? "PLAY";
        var enabled = ActionPanelControl?.PlayButton?.IsEnabled ?? true;
        SendToDashboard(new { type = "primaryAction", text, enabled });
    }

    private void PushProgressIdleToWebView()
    {
        SendToDashboard(new
        {
            type = "progress",
            state = "idle",
            pct = 0,
            speed = (string?)null,
            eta = (string?)null,
            title = (string?)null,
            subtitle = (string?)null,
        });
    }

    private void PushActiveTabToWebView()
    {
        var tab = _activeTopTab switch
        {
            TopTab.Mods => "catalog",
            TopTab.Multiplayer => "multiplayer",
            TopTab.Settings => "settings",
            _ => "dashboard",
        };
        SendToDashboard(new { type = "activeTab", tab });
    }

    private static string ResolveDescription(ModProfile p, string lang)
    {
        if (p.Description != null)
        {
            if (p.Description.TryGetValue(lang, out var d) && !string.IsNullOrWhiteSpace(d)) return d;
            if (p.Description.TryGetValue("en", out var de) && !string.IsNullOrWhiteSpace(de)) return de;
        }
        return p.Subtitle ?? string.Empty;
    }
#endif // ROLLBACK: closes the #if FALSE wrap that hides all Fase 5b bridge code above

    // REDESIGN-2: Sidebar (Support/Wiki) + Dashboard (PLAY/Settings/Change
    // Mod) handlers that drive the cinema view in PlayView. They forward
    // to the legacy ActionPanelControl / open external links / show a mod
    // picker popup. Earlier the block was wrapped in #if FALSE during the
    // rollback because the visible controls had been removed; the
    // redesign 2 XAML re-introduces matching x:Names so these are live
    // again.

    /// <summary>
    /// Hero PLAY button — synthesises a click on the (now-hidden)
    /// ActionPanelControl.PlayButton so the existing "play vs install vs
    /// update vs stop" state machine inside ActionPanel keeps owning
    /// the decision.
    /// </summary>
    private void DashboardPlayButton_Click(object sender, RoutedEventArgs e)
    {
        InvokeButtonClick(ActionPanelControl?.PlayButton);
    }

    /// <summary>
    /// Cinema-dashboard PAUSE button → forwards the click to the
    /// legacy <c>ProgressPanelControl.PauseButton</c>. That button's
    /// existing handler owns the pause/resume toggle for the active
    /// download. The legacy button is hidden inside LegacyPlayContent
    /// but its click logic still runs because handlers are attached
    /// at MainWindow ctor time, not at first display.
    /// </summary>
    private void DashboardPauseButton_Click(object sender, RoutedEventArgs e)
    {
        InvokeButtonClick(ProgressPanelControl?.PauseButton);
        // Repaint the icon immediately — the next 200ms pump tick
        // would also sync it, but doing it here avoids the lag.
        SyncDashboardProgressFromLegacyPanel();
    }

    /// <summary>
    /// Cinema-dashboard CANCEL button → forwards the click to the
    /// legacy <c>ProgressPanelControl.CancelButton</c>. Cancellation
    /// then flows through CancelButton_Click → operation cancellation
    /// token → ProgressState transitions back to Idle → the pump
    /// hides the action buttons on its next tick.
    /// </summary>
    private void DashboardCancelButton_Click(object sender, RoutedEventArgs e)
    {
        InvokeButtonClick(ProgressPanelControl?.CancelButton);
    }

    private void DashboardRetryButton_Click(object sender, RoutedEventArgs e)
        => ProgressActionRetry_Click(sender, e);

    /// <summary>
    /// Hero gear button → opens the per-mod settings popup. Used to
    /// surface the legacy <c>ActionPanelControl.MoreButton.ContextMenu</c>
    /// directly, but that menu's WPF-default look (rainbow icons,
    /// cramped padding, light-grey hover) clashed with the rest of
    /// the dorado-imperial chrome. The new popup mirrors the MODS
    /// popup styling (BgSidebar surface, BorderSecondary outline,
    /// gold accents, 12% dorado hover) and uses a flat list with
    /// sub-views for Paths / User data / Language so the top level
    /// stays compact. Each leaf forwards its click to the
    /// corresponding MenuItem so the existing handlers — and all
    /// the dialog wiring they own — keep working untouched.
    /// </summary>
    private void DashboardSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        // Toggle: the gear opens the per-mod Properties dialog, and
        // clicking it AGAIN while that dialog is open closes it (the
        // dialog is non-modal, so the gear stays clickable behind it).
        // Without this the click fell straight through to
        // OpenModPropertiesDialog, which closes the stale dialog and
        // opens a fresh one — so the user saw the menu "just reopen"
        // instead of closing. Close() raises Closed synchronously, whose
        // handler nulls _modPropertiesDialog and refreshes the chrome.
        if (_modPropertiesDialog != null)
        {
            _modPropertiesDialog.Close();
            return;
        }

        // Per user-redesign: gear opens the ModPropertiesDialog
        // directly. The previous SETTINGS popup (flat list of
        // maintenance/config actions) was folded into the dialog's
        // tabs (GENERAL / LOCAL FILES / USER DATA / LANGUAGE), so
        // the gear has a single destination for everything per-mod.
        OpenModPropertiesDialog(_updateService.Profile);
    }

    /// <summary>
    /// Brand-strip menu (the "AOE3 LAUNCHER" wordmark in the top-
    /// left of the sidebar acts as a Steam-style dropdown). Opens
    /// a popup with launcher-wide actions: Launcher settings,
    /// About, Exit. Per-mod settings live in the dashboard gear
    /// button, NOT here — the brand menu is launcher-level only.
    /// </summary>
    private void BrandMenuButton_Click(object sender, RoutedEventArgs e)
    {
        var btn = (System.Windows.Controls.Button)sender;

        // Toggle: if this same click is the one that just dismissed the brand
        // popup (StaysOpen=false auto-closes on the re-click), don't reopen it.
        if (Controls.ChromePopups.ConsumeToggleOff(btn))
            return;

        var popup = BuildBrandPopup(btn);

        // Light up the button for as long as the menu is showing: Tag
        // "open" drives the persistent highlight in the button template,
        // and the chevron flips ▾ → ▴ to read as "expanded". Both revert
        // on Closed (fires for click-away — StaysOpen=false — Esc, or an
        // item picking that sets IsOpen=false). char-from-hex instead of
        // "\uXXXX" literals so the source stays pure ASCII (some
        // round-trips mangle non-ASCII bytes).
        btn.Tag = "open";
        if (BrandChevron != null)
            BrandChevron.Text = ((char)0xE70E).ToString();   // ChevronUp

        popup.Closed += (_, _) =>
        {
            btn.Tag = null;
            if (BrandChevron != null)
                BrandChevron.Text = ((char)0xE70D).ToString();   // ChevronDown
        };

        popup.IsOpen = true;
    }

    private System.Windows.Controls.Primitives.Popup BuildBrandPopup(System.Windows.Controls.Button anchor)
    {
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = anchor,
            // Opens BELOW the wordmark — drops down into the
            // BgBase content area where the popup's BgPanelAlt
            // surface + gold border contrast cleanly. With the
            // sidebar gone (Steam-style horizontal nav), the
            // popup no longer needs the 12px horizontal offset
            // that used to push it out of the sidebar; the
            // wordmark is already at the top-left of the nav row.
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            HorizontalOffset = 0,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
        };

        // The two-tone rim its siblings already use: a bright 2px inner line inside a
        // 1px near-black outer band, so the card cuts itself out of ANY backdrop — the
        // hero image, the chrome, the content. A single brighter border was tried first
        // and the verdict was "yo lo veo igual", which is why this recipe exists.
        //
        // This popup used to be the documented EXCEPTION: one border, in gold. That rule
        // was written when the chrome was BgSidebar #314556; the bar is #0C131B now, and
        // a warm gold rim on a cold near-black bar is what made the menu read as
        // belonging to a different application. The gold survives where it still says
        // something — the "AOE3 LAUNCHER" caption below.
        var border = new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("ChromePopupBg"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("MenuBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupInner"),
            Padding = new Thickness(6),
            MinWidth = 260,
            MaxWidth = 320,
        };

        // Shadow on the OUTER band so it skirts the whole composite rim; on the inner
        // Border it would be clipped behind the black band.
        var rim = new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("MenuBorderOuter"),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupOuter"),
            Padding = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 4,
                Color = System.Windows.Media.Colors.Black,
                Opacity = 0.6,
            },
        };

        var content = new System.Windows.Controls.StackPanel();
        border.Child = content;
        rim.Child = border;
        ApplyPopupScale(rim);
        popup.Child = rim;

        // Header — same dorado caption treatment as the other
        // popups (SETTINGS / MODS).
        content.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = Strings.Get("BrandMenuTitle"),
            FontFamily = (System.Windows.Media.FontFamily)FindResource("BodyFont"),
            FontSize = (double)FindResource("SetGroupLabelSize"),
            FontWeight = FontWeights.Bold,
            Foreground = (System.Windows.Media.Brush)FindResource("UiTextFaint"),
            Margin = new Thickness(10, 6, 10, 4),
        });

        // Launcher settings — opens the existing LauncherSettingsDialog.
        // Reuses the LauncherSettingsButton_Click handler so the
        // dialog wiring (refresh-on-close, etc.) stays in one place.
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("BrandMenuLauncherSettings"),
            tooltip: Strings.Get("BrandMenuLauncherSettingsSubtitle"),
            click: () =>
            {
                popup.IsOpen = false;
                LauncherSettingsButton_Click(this, new RoutedEventArgs());
            }));

        // About — small info MessageBox with version + credits.
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("BrandMenuAbout"),
            tooltip: Strings.Get("BrandMenuAboutSubtitle"),
            click: () =>
            {
                popup.IsOpen = false;
                ShowAboutDialog();
            }));

        // The project's Discord. Here because this menu is the launcher's own — reachable from
        // every tab, from the first second, without the player having to already suspect that a
        // support channel exists. Before this there was NO route from the app to the project at
        // all: not a repo link, not a "report a bug", nothing.
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("BrandMenuCommunity"),
            tooltip: Strings.Get("BrandMenuCommunitySubtitle"),
            click: () =>
            {
                popup.IsOpen = false;
                Controls.SupportLink.Open();
            }));

        content.Children.Add(BuildSettingsDivider());

        // Exit — closes the launcher entirely.
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("BrandMenuExit"),
            tooltip: Strings.Get("BrandMenuExitSubtitle"),
            click: () =>
            {
                popup.IsOpen = false;
                // Real exit, through the one path that lets OnClosing still say "not yet" —
                // see RequestHardExit for why Application.Shutdown cannot be used here.
                RequestHardExit();
            }));

        // Single-open invariant + close-on-dialog-open + toggle (see ChromePopups).
        // Owner = the anchor button so a re-click toggles it off.
        Controls.ChromePopups.Track(popup, anchor);
        return popup;
    }

    /// <summary>
    /// Tiny "About" MessageBox — version string + credits. Used by
    /// the brand menu's About entry. Could grow into a real dialog
    /// with a links / system-info panel later; MessageBox is fine
    /// for the first cut.
    /// </summary>
    private void ShowAboutDialog()
    {
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "?";
        var body = Strings.Format("AboutDialogBody", version);
        ThemedConfirmDialog.Notice(this,
            Strings.Get("AboutDialogTitle"),
            body,
            ConfirmTone.Info);
    }

    // The custom title-bar min/max/close handlers + the maximize-glyph sync
    // moved to the shared controls:TitleBar (Controls/TitleBar.xaml.cs); the
    // brand button stays here as the bar's BarContent (BrandMenuButton_Click).



    // The dashboard hero's window-size scaling moved to the shared scaler
    // (Controls/UiScale.cs): see the UiScale.Attach(HeroContentGrid, PlayView,
    // 1500, 710, Kind.Render, (0,1)) call in the constructor. The reference,
    // [0.82, 1.0] band, bottom-left render-pin and the Display<->Ideal text
    // crispness toggle are all preserved there, so the hero looks identical;
    // the rest of the UI now rides the same scaler (Kind.Layout) per view.


    // -- Maximize-bounds fix (WM_GETMINMAXINFO) -----------------------------
    //
    // WPF + WindowStyle=None + WindowChrome has a long-standing bug: when
    // the window maximizes, Windows asks it how big it wants to be via
    // WM_GETMINMAXINFO. The default reply is "the whole monitor" which
    // means the maximized window COVERS the taskbar (and any other
    // appbars docked to screen edges). Native WindowStyle windows get
    // this for free because Windows clips them to the work area; styled
    // chrome windows have to do it themselves.
    //
    // Fix: hook the window's wndproc, intercept WM_GETMINMAXINFO,
    // and write back the MONITORINFO.rcWork rect — which is the
    // monitor's drawable area minus the taskbar and any docked
    // appbars. The launcher then maximizes correctly: full width,
    // full height ABOVE the taskbar.

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const int WM_GETMINMAXINFO = 0x0024;

    // -- Foreign shows (WM_SHOWWINDOW / WM_WINDOWPOSCHANGED) ----------------
    //
    // A launcher started into the tray keeps a hidden HWND around, and one morning that
    // HWND was on screen — maximized, black, no title bar — with WPF still certain it was
    // hidden: no ShowFromTray in the log, no visible=True, yet WS_VISIBLE on the window.
    // WPF does not paint a window it believes is hidden, so whoever calls ShowWindow on it
    // from outside gets exactly that black box. WPF's own Show() sets Visibility BEFORE its
    // ShowWindow, which is how these two messages can tell a foreign show from WPF's own.
    // The decision and the repair live in Services/TrayStartParking. In practice it is
    // WM_WINDOWPOSCHANGED that catches it — a ShowWindow(SW_SHOWMAXIMIZED) from another
    // process was re-hidden inside 300 ms through that branch; WM_SHOWWINDOW stays as the
    // cheaper first chance in case a show arrives without a position change.
    private const int WM_SHOWWINDOW = 0x0018;
    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int SWP_SHOWWINDOW = 0x0040;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var source = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_SHOWWINDOW && wParam != IntPtr.Zero)
        {
            try
            {
                Services.TrayStartParking.OnForeignShow(
                    this, "WM_SHOWWINDOW", (int)(lParam.ToInt64() & 0xFFFF), () => ShowFromTray());
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"WM_SHOWWINDOW hook failed: {ex.Message}");
            }
        }
        else if (msg == WM_WINDOWPOSCHANGED && lParam != IntPtr.Zero)
        {
            try
            {
                // WINDOWPOS: hwnd, hwndInsertAfter, x, y, cx, cy, flags.
                int flags = System.Runtime.InteropServices.Marshal.ReadInt32(
                    lParam, IntPtr.Size * 2 + sizeof(int) * 4);
                if ((flags & SWP_SHOWWINDOW) != 0)
                {
                    Services.TrayStartParking.OnForeignShow(
                        this, "WM_WINDOWPOSCHANGED", 0, () => ShowFromTray());
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"WM_WINDOWPOSCHANGED hook failed: {ex.Message}");
            }
        }

        if (msg == WM_GETMINMAXINFO)
        {
            try
            {
                var mmi = System.Runtime.InteropServices.Marshal.PtrToStructure<MINMAXINFO>(lParam);
                var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero)
                {
                    var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfo(monitor, ref info))
                    {
                        // Position the maximized window at the work
                        // area's top-left (relative to the monitor's
                        // own origin) and size it to the work area's
                        // dimensions — i.e. monitor minus taskbar /
                        // docked appbars.
                        mmi.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
                        mmi.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
                        mmi.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
                        mmi.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
                        mmi.ptMaxTrackSize.X = mmi.ptMaxSize.X;
                        mmi.ptMaxTrackSize.Y = mmi.ptMaxSize.Y;
                        System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
                        handled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"WM_GETMINMAXINFO hook failed: {ex.Message}");
            }
        }
        return IntPtr.Zero;
    }

    // -- Popup row primitive builders ---------------------------------------
    //
    // Shared by the brand popup in the title bar (BuildBrandPopup).
    // Originally built for the per-mod SETTINGS popup that lived behind
    // the gear button — that popup was folded into ModPropertiesDialog,
    // but the row + divider widgets still earn their keep elsewhere.

    /// <summary>The line between groups of a menu (103n to 103p).</summary>
    private FrameworkElement BuildSettingsDivider() => new System.Windows.Controls.Border
    {
        Height = 1,
        Background = (System.Windows.Media.Brush)FindResource("WindowFooterRule"),
        Margin = new Thickness(6, 4, 6, 4),
    };

    /// <summary>
    /// One row of a header menu: 32 px, its word, and at the right end a value in Consolas. No
    /// icons (BASE.md); what a row used to say underneath, it says as a tooltip, so nothing that
    /// was reachable stopped being.
    /// </summary>
    private System.Windows.Controls.Button BuildSettingsRow(string label, Action click,
        string? aux = null, bool destructive = false, string? tooltip = null)
    {
        var row = new System.Windows.Controls.Grid();
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = System.Windows.GridLength.Auto });

        var size = (double)FindResource("DialogBodySize");
        row.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = label ?? "",
            FontFamily = (System.Windows.Media.FontFamily)FindResource("BodyFont"),
            FontSize = size,
            LineHeight = size * 1.4,
            FontWeight = FontWeights.Medium,
            Foreground = (System.Windows.Media.Brush)FindResource(destructive ? "UiDangerText" : "UiBodyText"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (!string.IsNullOrEmpty(aux))
        {
            var value = new System.Windows.Controls.TextBlock
            {
                Text = aux,
                Style = (Style)FindResource("MenuRowAux"),
                Margin = new Thickness(10, 0, 0, 0),
            };
            System.Windows.Controls.Grid.SetColumn(value, 1);
            row.Children.Add(value);
        }

        var btn = new System.Windows.Controls.Button
        {
            Content = row,
            Style = (Style)FindResource("MenuRowButton"),
        };
        if (!string.IsNullOrEmpty(tooltip)) btn.ToolTip = WarsOfLibertyLauncher.TooltipHelper.Wrap(tooltip);
        System.Windows.Automation.AutomationProperties.SetName(btn, label ?? "");
        btn.Click += (_, _) => click();
        return btn;
    }

    /// <summary>
    /// Forwards a click to a legacy WPF MenuItem. Used by the new
    /// settings popup so each row delegates to the existing handler
    /// (paths picker / user-data dialog / language switch / etc.)
    /// rather than re-implementing the action.
    /// </summary>
    private static void RaiseMenuClick(System.Windows.Controls.MenuItem? item)
    {
        if (item == null) return;
        item.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent, item));
    }

    /// <summary>
    /// Pixel-snapped crisp text rendering for popup surfaces. WPF
    /// popups live in their own HwndSource separate from the main
    /// Window, so the TextOptions set on the Window root don't
    /// propagate into them — every popup looks fuzzy out of the box.
    /// Call this on each popup's root <see cref="UIElement"/> (Border,
    /// Window, etc.) right after construction to force Display mode
    /// + ClearType + Fixed hinting → glyphs align to pixel and look
    /// crisp at the small popup font sizes (10–13pt).
    /// </summary>
    /// <summary>
    /// Crispness + window-size scaling for the code-built popups (brand menu,
    /// mod-switch). They live in their own top-level visual tree, out of reach
    /// of the per-view content-root transform, so they read
    /// <see cref="UiScale.Current"/> to match the shell. At 1.0 (the default
    /// window) this is an identity transform + the Display/ClearType/Fixed trio
    /// — identical to the old anti-blur pass; below 1.0 it shrinks the popup and
    /// flips to the Ideal/Grayscale/Animated text mode WPF uses under a transform.
    /// </summary>
    private static void ApplyPopupScale(System.Windows.FrameworkElement element)
    {
        if (element == null) return;
        double s = UiScale.Current;
        element.LayoutTransform = s < 0.999
            ? new System.Windows.Media.ScaleTransform(s, s)
            : System.Windows.Media.Transform.Identity;
        UiScale.SetTextCrispForScale(element, s);
    }

    /// <summary>
    /// Hero CHANGE MOD button → opens a popup listing only the mods
    /// the user has installed (active mod always shown, even when
    /// missing on disk, so the picker never looks empty). Discovering
    /// or installing new mods is a Catalog flow, not a Dashboard one
    /// — Change Mod is purely "switch between things I can actually
    /// play right now".
    ///
    /// Placement is Top: the popup expands UPWARD from the button so
    /// it doesn't shoot off the bottom of the window. Centred
    /// horizontally over the button so it reads as anchored to the
    /// click target instead of floating off to one side.
    /// </summary>
    private void DashboardChangeModButton_Click(object sender, RoutedEventArgs e)
    {
        var btn = (System.Windows.Controls.Button)sender;

        // Toggle — same field-based model as the gear (DashboardSettingsButton_Click):
        // if a MODS popup is already live, this click closes it instead of reopening.
        // The field survives the StaysOpen=false auto-dismiss race because its Closed
        // handler (below) clears it DEFERRED at Background priority — after this Click
        // has already run — so re-clicking the button reliably lands here and returns.
        if (_modSwitchPopup != null)
        {
            _modSwitchPopup.IsOpen = false; // the Closed handler clears the field
            return;
        }

        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = btn,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
            // Best-guess initial offset based on MinWidth — recomputed
            // in the Opened handler below once the popup measures its
            // actual width from its contents.
            HorizontalOffset = (btn.ActualWidth - 240) / 2.0,
            // Small breathing-room gap between popup and button.
            VerticalOffset = -6,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
        };

        // Single-open invariant + close-on-dialog-open (see ChromePopups):
        // mutually exclusive with the brand popup and closed automatically when the
        // gear (ModPropertiesDialog) or any other dialog opens. The TOGGLE itself is
        // now owned by the _modSwitchPopup field (above), not ConsumeToggleOff.
        Controls.ChromePopups.Track(popup, btn);

        // Field-based toggle: remember this popup, and clear the field when it
        // closes — but DEFERRED to Background priority so the clear runs AFTER the
        // opener's Click (Input priority always beats Background). That ordering is
        // what defeats the StaysOpen=false auto-dismiss/Click race: on a re-click,
        // mouse-down auto-dismisses the popup and QUEUES this clear, then Click fires
        // with the field still non-null → the gate above closes and returns (no
        // reopen). An outside click just closes it and the field clears momentarily
        // after, so the next MODS click opens fresh.
        _modSwitchPopup = popup;
        popup.Closed += (_, _) =>
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    if (ReferenceEquals(_modSwitchPopup, popup))
                        _modSwitchPopup = null;
                }));

        // Two-tone "punched out" rim — same recipe as the gear
        // ContextMenu's template in ActionPanel.xaml: outer 1px
        // near-black band (visible against bright backdrops like
        // the title bar / hero image) + inner 2px MenuBorder
        // bright line (visible against the dark popup interior).
        // Together they form a crisp 3px boundary that reads as a
        // discrete card no matter what's behind it. The drop
        // shadow lives on the OUTER band so it skirts the whole
        // composite rim instead of being clipped by the inner one.
        var panel = new System.Windows.Controls.Border
        {
            // ChromePopupBg, not BgSidebar: that brush is literally the colour the title
            // bar had before the redesign, so this menu was still wearing it while the
            // bar it drops from had moved on.
            Background = (System.Windows.Media.Brush)FindResource("ChromePopupBg"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("MenuBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupInner"),
            Padding = new Thickness(10),
            // Auto-sized to its content — same guardrails as the
            // SETTINGS popup so the two read as a matched pair.
            MinWidth = 240,
            MaxWidth = 360,
        };
        var rim = new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("MenuBorderOuter"),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupOuter"),
            Padding = new Thickness(1),
            Child = panel,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 4,
                Color = System.Windows.Media.Colors.Black,
                Opacity = 0.6,
            },
        };

        // Auto-width centring — same trick as the Settings popup.
        popup.Opened += (_, _) =>
        {
            if (popup.Child is FrameworkElement fe && fe.ActualWidth > 0)
            {
                // fe (the rim) carries the popup scale as a LayoutTransform, so
                // its rendered width is ActualWidth × the scale — centre on that
                // (× 1.0 = unchanged at the default window).
                popup.HorizontalOffset = (btn.ActualWidth - fe.ActualWidth * UiScale.Current) / 2.0;
            }
        };

        var stack = new System.Windows.Controls.StackPanel();
        panel.Child = stack;
        ApplyPopupScale(rim);
        popup.Child = rim;

        // Header: small dorado caption so the popup feels like a
        // titled menu instead of a bare list.
        stack.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = Strings.Get("DashboardChangeMod"),
            FontFamily = (System.Windows.Media.FontFamily)FindResource("DisplayFont"),
            FontSize = (double)FindResource("FontSizeCaption"),
            FontWeight = FontWeights.SemiBold,
            Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush"),
            Margin = new Thickness(8, 4, 8, 8),
        });

        // Filter to mods in the user's personal collection (added via
        // the Workshop) plus all built-ins (always implicit). The
        // active mod is always included as a safety net so the popup
        // is never empty — covers the edge case where the user
        // removed their last added mod while it was active.
        //
        // Ordering: favorites first (Steam-style pin), then most recently
        // played, then alphabetically — see ModOrdering.OrderForSwitcher, which
        // holds the rule so it can be unit-tested off the UI thread.
        var activeId = _updateService?.Profile?.Id;
        var collection = ModOrdering.OrderForSwitcher(
            ModRegistry.All.Where(p => _config.IsUserMod(p.Id)
                        || string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase)),
            _config.IsFavoriteMod,
            LastPlayedOf);

        if (collection.Count == 0)
        {
            stack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = Strings.Get("ModSelectorNotInstalled"),
                Foreground = (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
                FontSize = (double)FindResource("FontSizeBody"),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(8, 8, 8, 12),
            });
        }

        foreach (var p in collection)
        {
            var isActive = string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase);
            var item = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("SidebarSecondaryButton"),
                Margin = new Thickness(0, 2, 0, 2),
                Padding = new Thickness(12, 10, 12, 10),
                // 12% dorado tint on the active row — pulls from the
                // centralized TintGoldHover token so a palette swap in
                // Colors.xaml automatically retints this row instead of
                // leaving an orphan literal.
                Background = isActive
                    ? (System.Windows.Media.Brush)FindResource("TintGoldHover")
                    : System.Windows.Media.Brushes.Transparent,
                Content = BuildModSwitchRow(p, isActive),
            };
            var profile = p;
            item.Click += (_, _) =>
            {
                popup.IsOpen = false;
                if (!string.Equals(profile.Id, activeId, StringComparison.OrdinalIgnoreCase))
                    LoadModProfile(profile);
            };
            // (Steam-style right-click context menu removed — per
            // user request the MODS popup is now a pure "switch
            // active mod" list with nothing else. Per-mod admin
            // actions live in the gear button's Administrar
            // submenu / Properties dialog instead.)
            stack.Children.Add(item);
        }

        // ---- Multi-install: quick-switch between copies of the active mod ----
        AppendInstallCopiesToModPopup(stack, popup);

        popup.IsOpen = true;
    }

    /// <summary>
    /// One row of the MODS switcher: state glyph, name + subtitle, "Played X ago",
    /// favourite star.
    ///
    /// A GRID, not the horizontal StackPanel this used to be, for two reasons: the
    /// recency text has to sit hard right (a StackPanel can only pack left), and a
    /// horizontal StackPanel measures its children with INFINITE width, which makes
    /// the name's CharacterEllipsis inert — a long mod name grew the popup instead of
    /// trimming. In a star-sized column the trimming finally works. (Same lesson as
    /// the rooms table.)
    /// </summary>
    private FrameworkElement BuildModSwitchRow(ModProfile p, bool isActive)
    {
        var row = new System.Windows.Controls.Grid();
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        { Width = GridLength.Auto });                                   // mod icon
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        { Width = new GridLength(1, GridUnitType.Star) });               // name + subtitle
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        { Width = GridLength.Auto });                                   // played-ago
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        { Width = GridLength.Auto });                                   // active check
        row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        { Width = GridLength.Auto });                                   // favourite star

        //  CheckMark when active,  otherwise.
        var glyph = new System.Windows.Controls.TextBlock
        {
            Text = isActive ? "" : "",
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 12,
            Width = 18,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = isActive
                ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                : (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
        };
        // The checkmark moved off the left edge — the mod's own icon leads the row now —
        // to its own column beside the favourite star, where it REINFORCES the gold bold
        // name instead of being the only active-mod signal. Inactive rows show nothing:
        // the old placeholder glyph would read as a second, meaningless icon now that a
        // real one sits at the start of the row. Set here with escapes rather than in the
        // initialiser so the literal Segoe MDL2 code points stay readable in source.
        glyph.Text = isActive ? "" : "";
        glyph.Width = double.NaN;
        glyph.Margin = new Thickness(6, 0, 6, 0);
        System.Windows.Controls.Grid.SetColumn(glyph, 3);
        row.Children.Add(glyph);

        // Same disc the Workshop cards use, so a mod looks identical wherever it appears.
        var modIcon = BuildModIconDisc(p, 24, SafeBrush(p.AccentColor, "#3a3d44"));
        modIcon.Margin = new Thickness(0, 0, 10, 0);
        System.Windows.Controls.Grid.SetColumn(modIcon, 0);
        row.Children.Add(modIcon);

        // Label + subtitle stacked vertically so each mod entry shows its display
        // name plus the short Subtitle from ModProfile ("Launcher", "Asian Dynasties
        // overhaul", etc.). Matches the per-row "what is this?" affordance of the
        // SETTINGS popup so the two read as a pair stylistically.
        var labels = new System.Windows.Controls.StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new System.Windows.Controls.TextBlock
                {
                    Text = p.DisplayName,
                    FontFamily = (System.Windows.Media.FontFamily)FindResource("DisplayFont"),
                    FontSize = (double)FindResource("FontSizeBody"),
                    FontWeight = isActive ? FontWeights.Bold : FontWeights.Medium,
                    // Active row reads dorado; inactive rows use the cool secondary
                    // so the gold/cool tonal contrast matches the main UI.
                    Foreground = isActive
                        ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                        : (System.Windows.Media.Brush)FindResource("ChromeTextStrong"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                new System.Windows.Controls.TextBlock
                {
                    Text = p.Subtitle ?? "",
                    FontSize = (double)FindResource("FontSizeCaption"),
                    FontWeight = FontWeights.Normal,
                    Foreground = (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
                        Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Visibility = string.IsNullOrWhiteSpace(p.Subtitle)
                        ? Visibility.Collapsed
                        : Visibility.Visible,
                },
            },
        };
        System.Windows.Controls.Grid.SetColumn(labels, 1);
        row.Children.Add(labels);

        // Recency hint — the "why is this one at the top" explanation for the
        // most-recently-played ordering. Quiet on purpose: it's context, not a label.
        var played = new System.Windows.Controls.TextBlock
        {
            Text = LastPlayedLabel(p.Id),
            FontSize = (double)FindResource("FontSizeCaption"),
            // ChromeTextDim is already the ramp's quiet rung (5.70:1 here); an Opacity on
            // top took it to 3.89:1 and cost the line ClearType for nothing.
            Foreground = (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Controls.Grid.SetColumn(played, 2);
        row.Children.Add(played);

        // Favorite star () — small dorado pin when the user has starred this
        // mod. Collapsed (no horizontal gap consumed) when not favourited.
        var star = new System.Windows.Controls.TextBlock
        {
            Text = "",
            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            FontSize = 12,
            Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush"),
            Margin = new Thickness(8, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = _config.IsFavoriteMod(p.Id)
                ? System.Windows.Visibility.Visible
                : System.Windows.Visibility.Collapsed,
        };
        System.Windows.Controls.Grid.SetColumn(star, 4);
        row.Children.Add(star);

        return row;
    }

    /// <summary>
    /// Shows/updates the dashboard hero's "active copy" chip. Only visible when the
    /// active mod has 2+ registered copies (HasMultipleInstalls) — for a single install
    /// the folder name is redundant with the title, so the chip stays hidden and the hero
    /// looks exactly as before. The label is the ACTIVE copy's real folder leaf (same
    /// CopyDisplayLabel source the switcher uses), so the user always knows which copy PLAY
    /// will launch. Clicking the chip opens the same copy switcher as the MODS button.
    /// </summary>
    private void RefreshActiveCopyChip()
    {
        if (DashboardCopyChip == null) return;
        var st = _config.GetActiveState();
        var path = _updateService?.InstallPath;
        if (st.HasMultipleInstalls && !string.IsNullOrWhiteSpace(path))
        {
            DashboardCopyText.Text = CopyDisplayLabel(null, path);
            DashboardCopyChip.Visibility = Visibility.Visible;
        }
        else
        {
            DashboardCopyChip.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// When the given mod was last played, or null if never.
    ///
    /// Reads the dictionary DIRECTLY instead of going through
    /// <c>_config.GetState(id)</c>: GetState CREATES the entry when it's missing, so
    /// merely rendering the switcher would write a blank ModState into the config for
    /// every mod the user has never touched.
    /// </summary>
    private DateTime? LastPlayedOf(string modId)
        => _config.Mods.TryGetValue(modId, out var st) ? st.LastPlayedUtc : null;

    /// <summary>
    /// "Played 2 h ago" / "Not played yet" for a switcher row.
    /// </summary>
    private string LastPlayedLabel(string modId)
    {
        var played = LastPlayedOf(modId);
        if (played == null) return Strings.Get("ModSwitchNeverPlayed");
        return Strings.Format("ModSwitchPlayedAgo",
            RoomAgeFormat.Coarse(DateTime.UtcNow - played.Value));
    }

    /// <summary>
    /// Friendly label for an install copy: its explicit user label, else the
    /// install folder's leaf name.
    /// </summary>
    private static string CopyDisplayLabel(string? label, string? installPath)
    {
        if (!string.IsNullOrWhiteSpace(label)) return label!.Trim();
        var leaf = Path.GetFileName((installPath ?? "").TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(leaf) ? (installPath ?? "") : leaf;
    }

    /// <summary>
    /// Appends a "switch active copy" section to the MODS popup when the active
    /// mod has more than one registered install. One row per copy (active marked
    /// with a check); clicking an inactive copy switches to it via
    /// <see cref="SwitchActiveInstallAsync"/>.
    /// </summary>
    private void AppendInstallCopiesToModPopup(
        System.Windows.Controls.StackPanel stack,
        System.Windows.Controls.Primitives.Popup popup)
    {
        var state = _config.GetActiveState();
        if (!state.HasMultipleInstalls) return;

        // Only show copies whose folder still exists on disk. A registration whose
        // folder was deleted outside the launcher (a "phantom") must not appear — but
        // the entry stays in config (a disconnected drive re-appears when reconnected);
        // the user can forget it permanently from Properties → Local files → "Manage installs".
        var liveOthers = new List<ModInstall>();
        foreach (var o in state.OtherInstalls)
        {
            if (string.IsNullOrWhiteSpace(o.InstallPath)) continue;
            if (ModState.PathEquals(o.InstallPath, state.InstallPath)) continue;
            try { if (!Directory.Exists(o.InstallPath)) continue; } catch { continue; }
            liveOthers.Add(o);
        }
        if (liveOthers.Count == 0) return;   // no real extra copies → collapse the section

        stack.Children.Add(new System.Windows.Controls.Border
        {
            Height = 1,
            Background = (System.Windows.Media.Brush)FindResource("MpDivider"),
            Margin = new Thickness(8, 8, 8, 6),
        });
        stack.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = Strings.Get("InstallCopiesHeader"),
            FontFamily = (System.Windows.Media.FontFamily)FindResource("DisplayFont"),
            FontSize = (double)FindResource("FontSizeCaption"),
            FontWeight = FontWeights.SemiBold,
            Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush"),
            Margin = new Thickness(8, 2, 8, 6),
        });

        // Names derive from the real FOLDER (pass null → folder leaf), so a stale custom label
        // from the removed rename feature never shows.
        var rows = new List<(string Id, string Label, string Path, bool IsActive)>
        {
            (state.ActiveInstallId,
             CopyDisplayLabel(null, state.InstallPath),
             state.InstallPath, true),
        };
        foreach (var o in liveOthers)
            rows.Add((o.Id, CopyDisplayLabel(null, o.InstallPath), o.InstallPath, false));

        // Make every label unique for display (parent folder, then a stable #N) so the
        // switcher never shows two identical rows — see PathDisplay.DisambiguateLabels.
        var uniqueLabels = PathDisplay.DisambiguateLabels(
            rows.Select(r => (r.Label, r.Path)).ToList());
        for (int i = 0; i < rows.Count; i++)
            rows[i] = (rows[i].Id, uniqueLabels[i], rows[i].Path, rows[i].IsActive);

        foreach (var row in rows)
        {
            bool isAct = row.IsActive;
            var btn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("SidebarSecondaryButton"),
                Margin = new Thickness(0, 2, 0, 2),
                Padding = new Thickness(12, 8, 12, 8),
                Background = isAct
                    ? (System.Windows.Media.Brush)FindResource("TintGoldHover")
                    : System.Windows.Media.Brushes.Transparent,
                Content = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    Children =
                    {
                        new System.Windows.Controls.TextBlock
                        {
                            Text = isAct ? "" : "", // CheckMark / Folder
                            FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                            FontSize = 12,
                            Width = 18,
                            Margin = new Thickness(0, 0, 10, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = isAct
                                ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                                : (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
                        },
                        new System.Windows.Controls.StackPanel
                        {
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                new System.Windows.Controls.TextBlock
                                {
                                    Text = row.Label,
                                    FontFamily = (System.Windows.Media.FontFamily)FindResource("DisplayFont"),
                                    FontSize = (double)FindResource("FontSizeBody"),
                                    FontWeight = isAct ? FontWeights.Bold : FontWeights.Medium,
                                    Foreground = isAct
                                        ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                                        : (System.Windows.Media.Brush)FindResource("ChromeTextStrong"),
                                    TextTrimming = TextTrimming.CharacterEllipsis,
                                },
                                new System.Windows.Controls.TextBlock
                                {
                                    Text = PathDisplay.CompactPathMiddle(row.Path),
                                    FontSize = (double)FindResource("FontSizeCaption"),
                                    Foreground = (System.Windows.Media.Brush)FindResource("ChromeTextDim"),
                                                        Margin = new Thickness(0, 1, 0, 0),
                                    TextTrimming = TextTrimming.CharacterEllipsis,
                                    MaxWidth = 280,
                                },
                            },
                        },
                    },
                },
            };
            var id = row.Id;
            btn.Click += async (_, _) =>
            {
                popup.IsOpen = false;
                if (!isAct) await SwitchActiveInstallAsync(id);
            };

            // The switcher popup is a pure copy SELECTOR: every row just switches.
            // Forgetting a registered copy (the remove-from-list action) lives only
            // in Properties > Local files > "Manage installs", not here.
            stack.Children.Add(btn);
        }
    }

    /// <summary>
    /// Tiny helper: synthesise a Button.Click without relying on the
    /// button being attached to the visual tree of the current logical
    /// focus. RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))
    /// runs whatever handlers were wired up at construction time (which
    /// is what we want here — every ActionPanel button has its handler
    /// attached during MainWindow's ctor).
    /// </summary>
    private static void InvokeButtonClick(System.Windows.Controls.Button? btn)
    {
        if (btn == null) return;
        btn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, btn));
    }

    /// <summary>
    /// Shell out to the OS default browser. Best-effort: a logged failure beats a
    /// crash if the user's system has no default browser registered (rare on
    /// Windows but possible on stripped down installs). Routed through
    /// <see cref="SafeUrl"/> because one caller passes
    /// <c>config.OfficialWebsite</c>, which lives in a user-writable JSON file.
    /// </summary>
    private static void OpenExternalUrl(string url) => SafeUrl.TryOpen(url);
    // (end of REDESIGN-2 sidebar + dashboard handlers)

    /// <summary>
    /// "Open settings" button inside the Settings top-tab. Routes through
    /// the existing LauncherSettingsButton_Click so the dialog wiring (and
    /// the refresh-after-close logic) stays in one place.
    /// </summary>
    private void OpenSettingsTabButton_Click(object sender, RoutedEventArgs e)
    {
        LauncherSettingsButton_Click(sender, e);
    }

    private void TabNoticias_Click(object sender, RoutedEventArgs e) => SwitchContentTab(ContentTab.Noticias);
    private void TabChangelog_Click(object sender, RoutedEventArgs e) => SwitchContentTab(ContentTab.Changelog);
    private void TabAyuda_Click(object sender, RoutedEventArgs e) => SwitchContentTab(ContentTab.Ayuda);

    private void SwitchContentTab(ContentTab tab)
    {
        _activeTab = tab;
        MainTabsControl.NoticiasContent.Visibility = tab == ContentTab.Noticias ? Visibility.Visible : Visibility.Collapsed;
        MainTabsControl.ChangelogContent.Visibility = tab == ContentTab.Changelog ? Visibility.Visible : Visibility.Collapsed;
        MainTabsControl.AyudaContent.Visibility = tab == ContentTab.Ayuda ? Visibility.Visible : Visibility.Collapsed;

        // Lazy-fill changelog and help so an empty profile shows a friendly
        // message instead of nothing.
        if (tab == ContentTab.Changelog)
            MainTabsControl.ChangelogText.Text = Strings.Get("ChangelogPlaceholder");
        else if (tab == ContentTab.Ayuda)
            MainTabsControl.HelpText.Text = Strings.Get("HelpDefaultBody");

        RefreshTabsHighlight();
    }

    /// <summary>
    /// Click handler for the "Open folder" sidebar button — opens the active
    /// mod's install path (or the AoE3 root for in-place mods, since that's
    /// where the mod's files live).
    /// </summary>
    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var path = _updateService.InstallPath;
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
        {
            SetStatus(Strings.Get("StatusNotInstalled"));
            return;
        }
        OpenFolderInExplorer(path);
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;

        var profile = _updateService.Profile;

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Strings.Format("DlgFolderPickerTitle", profile.DisplayName),
            Multiselect = false
        };

        if (!string.IsNullOrEmpty(_updateService.InstallPath)
            && Directory.Exists(_updateService.InstallPath))
        {
            dialog.InitialDirectory = _updateService.InstallPath;
        }

        if (dialog.ShowDialog(this) != true) return;

        // TrimEndingDirectorySeparator keeps a root whole: a picked "D:\" must stay "D:\", never
        // the bare "D:", which is drive-RELATIVE wherever it is used as a folder on its own
        // (GetFullPath, Directory.Exists, a saved path). Path.Combine("D:", x) is "D:\x" on .NET.
        var chosen = Path.TrimEndingDirectorySeparator(dialog.FolderName);

        // Be tolerant: try the folder itself + mod-named subfolders, then a
        // bounded deep scan of the chosen tree (so the user can point at any
        // reasonable ancestor — the AoE3 root, a "Games" parent — and the
        // install is still found). Content-based, name-independent; the marker
        // keeps a vanilla AoE3 folder from passing as WoL.
        string? resolved = ResolvePickedModInstall(chosen, profile, out var reason);

        if (resolved == null)
        {
            DiagnosticLog.Write($"Change mod folder ('{profile.Id}'): rejected '{chosen}' (reason={reason}).");
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgInvalidFolderTitle"),
                InvalidFolderMessage(profile, reason),
                ConfirmTone.Caution);
            return;
        }

        var st = _config.GetActiveState();
        // Re-pointing the active install at a path that's already registered as an
        // inactive copy would leave a duplicate/phantom in the switcher — drop it first.
        st.OtherInstalls.RemoveAll(i => ModState.PathEquals(i.InstallPath, resolved));
        st.InstallPath = resolved;
        _config.Save();
        // Readback diagnostic: a report showed this write not surviving into the
        // subsequent CheckAsync's ResolveInstallPath (read back empty, no reject
        // log). Capture the exact ids/state so a future bundle pins that paradox.
        DiagnosticLog.Write(
            $"Change mod folder: set active install for '{profile.Id}' -> '{resolved}'. " +
            $"Readback: serviceProfile='{_updateService.Profile.Id}', activeModId='{_config.ActiveModId}', " +
            $"getActiveState='{st.InstallPath}', getState('{_updateService.Profile.Id}')=" +
            $"'{_config.GetState(_updateService.Profile.Id).InstallPath}'.");
        InvalidateActiveModCheckCache();
        // Pass the picked path THROUGH the check so it's adopted directly — the
        // config write above was observed not surviving the read in ResolveInstallPath.
        await CheckAsync(forceInstallPath: resolved);
        // Keep an open Mod Properties window in sync with the new mod path /
        // re-detected version once the async re-check completes.
        _modPropertiesDialog?.RefreshData();
    }

    /// <summary>
    /// Lightweight "is this folder an install of the given mod" check used
    /// by the manual folder picker. Primary signal is the profile's probe
    /// file — same one the install pipeline writes and the uninstaller
    /// looks for. For WoL specifically (the only mod that also has an Inno
    /// Setup registry footprint) we fall back to <see cref="RegistryService.IsValidInstall"/>
    /// so existing legacy installs without the modern probe file still
    /// resolve.
    /// </summary>
    private static bool LooksLikeModInstall(string candidate, ModProfile profile)
    {
        // Content check (probe file + optional marker), name-independent. The
        // marker keeps a manually-picked vanilla AoE3 folder from passing as
        // WoL — its probe file (data\stringtabley.xml) exists in vanilla too.
        if (ModInstallProbe.LooksLikeModInstall(candidate, profile))
            return true;

        // Backwards-compat for WoL installs from the Inno-installer era,
        // which may predate the probe-file-based detection. Other mods don't
        // touch this registry path so the check is cheap and silent for them.
        if (string.Equals(profile.Id, ModRegistry.WolId, StringComparison.OrdinalIgnoreCase)
            && RegistryService.IsValidInstall(candidate))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Resolve the real mod-install folder from a user-picked folder. Tries the
    /// shallow candidates first (the folder itself, a mod-named subfolder, the
    /// default-install leaf); if none match, does a BOUNDED deep scan of the
    /// chosen subtree (<see cref="ModInstallScanner.FindDeep"/>, skipping system
    /// dirs). Because the user explicitly pointed at this folder, scanning a few
    /// levels down is safe and forgiving — point at any reasonable ancestor (a
    /// parent, a "Games" folder) and the install is still found. Returns the
    /// resolved install path, or null when nothing under the tree looks like a
    /// real install of this mod.
    /// </summary>
    private static string? ResolvePickedModInstall(string chosen, ModProfile profile)
        => ResolvePickedModInstall(chosen, profile, out _);

    /// <summary>
    /// Overload that also reports, via <paramref name="bestReason"/>, the most
    /// informative failure across the tried candidates (MarkerMissing &gt;
    /// ProbeMissing &gt; NotADirectory) so the caller can name the missing signal
    /// in the rejection message. Every step is written to the diagnostic log —
    /// the manual picker was previously silent, so a rejection left no trace in a
    /// shared diagnostic bundle.
    /// </summary>
    private static string? ResolvePickedModInstall(string chosen, ModProfile profile, out ProbeOutcome bestReason)
    {
        // A root stays whole, and one a caller already trimmed to "D:" gets its separator back:
        // the folder itself is the first candidate, probed and possibly saved as it is, and a bare
        // "D:" used on its own is drive-RELATIVE. (The Path.Combine candidates were fine either
        // way: on .NET, Path.Combine("D:", x) is "D:\x".)
        chosen = Path.TrimEndingDirectorySeparator(chosen);
        if (chosen.Length == 2 && chosen[1] == ':' && char.IsAsciiLetter(chosen[0])) chosen += "\\";
        bestReason = ProbeOutcome.NotADirectory;

        // Same order as always — the folder itself, then one named after the mod, then the
        // catalog's defaultFolder leaf — but through the CLEAN name: a display name with a colon
        // is not a folder name, and one shaped "X: …" made Path.Combine drop `chosen` entirely.
        var candidates = new List<string> { chosen, Path.Combine(chosen, SafeFolderName.ForProfile(profile)) };
        var defaultLeaf = Path.GetFileName(profile.DefaultInstallFolder?.TrimEnd('\\', '/') ?? "");
        if (!string.IsNullOrEmpty(defaultLeaf))
        {
            var leafCandidate = Path.Combine(chosen, SafeFolderName.From(defaultLeaf, profile.Id));
            if (!candidates.Contains(leafCandidate, StringComparer.OrdinalIgnoreCase))
                candidates.Add(leafCandidate);
        }

        DiagnosticLog.Write($"ResolvePickedModInstall ('{profile.Id}'): chosen='{chosen}', {candidates.Count} candidate(s).");
        foreach (var candidate in candidates)
        {
            var outcome = ModInstallProbe.Inspect(candidate, profile);
            DiagnosticLog.Write($"  candidate '{candidate}' -> {outcome}");
            if (outcome == ProbeOutcome.Match)
            {
                bestReason = ProbeOutcome.Match;
                return Path.TrimEndingDirectorySeparator(candidate);
            }
            // Keep the closest-to-a-real-install reason (higher enum = more install-like).
            if (outcome > bestReason)
                bestReason = outcome;

            // WoL legacy Inno-registry install without the modern probe/marker still counts.
            if (string.Equals(profile.Id, ModRegistry.WolId, StringComparison.OrdinalIgnoreCase)
                && RegistryService.IsValidInstall(candidate))
            {
                DiagnosticLog.Write($"  candidate '{candidate}' -> accepted via WoL Inno-registry fallback.");
                bestReason = ProbeOutcome.Match;
                return Path.TrimEndingDirectorySeparator(candidate);
            }
        }

        // Deep scan of the chosen tree (bounded depth, system dirs skipped).
        var hit = ModInstallScanner.FindDeep(chosen, profile, maxDepth: 4).FirstOrDefault();
        if (hit != null)
        {
            DiagnosticLog.Write($"  deep scan (depth 4) matched '{hit}'.");
            bestReason = ProbeOutcome.Match;
            return Path.TrimEndingDirectorySeparator(hit);
        }

        DiagnosticLog.Write($"ResolvePickedModInstall ('{profile.Id}'): no match; best reason = {bestReason}.");
        return null;
    }

    /// <summary>
    /// Message body for a rejected manual folder pick, chosen by the closest
    /// failure reason: a folder that has the probe but lacks the mod's content
    /// marker looks like a base-game / incomplete install, so we say so and name
    /// the marker; anything else lists the content signals we expected to find.
    /// </summary>
    private static string InvalidFolderMessage(ModProfile profile, ProbeOutcome reason)
    {
        // The mod's own files are here but the base game underneath isn't — the
        // folder is only the mod's overlay (a leftover manual download), not a
        // full install. Point the user at installing it properly.
        if (reason == ProbeOutcome.EngineMissing)
            return Strings.Format("DlgInvalidFolderEngineBody", profile.DisplayName);

        // Every content signal is present, so the generic "we expected <probe> + <marker>"
        // message would name two files that ARE there. Say what is actually wrong.
        if (reason == ProbeOutcome.InstallInProgress)
            return Strings.Format("DlgInvalidFolderInProgressBody", profile.DisplayName);

        if (reason == ProbeOutcome.MarkerMissing && !string.IsNullOrEmpty(profile.InstallMarker))
            return Strings.Format("DlgInvalidFolderMarkerBody", profile.DisplayName, profile.InstallMarker);

        var expected = string.IsNullOrEmpty(profile.InstallProbeFile)
            ? "(unknown probe file)"
            : profile.InstallProbeFile;
        if (!string.IsNullOrEmpty(profile.InstallMarker))
            expected += " + " + profile.InstallMarker;
        return Strings.Format("DlgInvalidFolderBody", profile.DisplayName, expected);
    }

    /// <summary>
    /// Register an EXISTING install folder as an inactive copy of the active mod — adopts a
    /// real install already on disk WITHOUT reinstalling. Reuses the same folder picker +
    /// content probe as "Change mod folder"; validates it's a real install of this mod, then
    /// appends it via <see cref="ModState.RegisterInstall"/> (deduped). Returns true if added.
    /// </summary>
    private bool AddExistingCopy()
    {
        var profile = _updateService.Profile;
        if (profile.IsStockGame) return false;

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Strings.Format("DlgFolderPickerTitle", profile.DisplayName),
            Multiselect = false,
        };
        if (!string.IsNullOrEmpty(_updateService.InstallPath) && Directory.Exists(_updateService.InstallPath))
            dialog.InitialDirectory = _updateService.InstallPath;
        if (dialog.ShowDialog(this) != true) return false;

        // TrimEndingDirectorySeparator keeps a root whole: a picked "D:\" must stay "D:\", never
        // the bare "D:", which is drive-RELATIVE wherever it is used as a folder on its own
        // (GetFullPath, Directory.Exists, a saved path). Path.Combine("D:", x) is "D:\x" on .NET.
        var chosen = Path.TrimEndingDirectorySeparator(dialog.FolderName);
        string? resolved = ResolvePickedModInstall(chosen, profile, out var reason);

        if (resolved == null)
        {
            DiagnosticLog.Write($"Add existing folder ('{profile.Id}'): rejected '{chosen}' (reason={reason}).");
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgInvalidFolderTitle"),
                InvalidFolderMessage(profile, reason),
                ConfirmTone.Caution);
            return false;
        }

        var st = _config.GetActiveState();

        // No active install yet? "Add existing folder" on a not-installed mod must
        // ADOPT the picked folder as the ACTIVE install — otherwise RegisterInstall
        // files it as an inactive copy and the mod keeps reading "not installed".
        // Route it through the same forced-adoption path as "Change mod folder".
        if (string.IsNullOrEmpty(st.InstallPath))
        {
            st.OtherInstalls.RemoveAll(i => ModState.PathEquals(i.InstallPath, resolved));
            st.InstallPath = resolved;
            _config.Save();
            DiagnosticLog.Write(
                $"Add existing folder ('{profile.Id}'): no active install — adopted '{resolved}' as ACTIVE.");
            InvalidateActiveModCheckCache();
            _ = CheckAsync(forceInstallPath: resolved);
            _modPropertiesDialog?.RefreshData();
            return true;
        }

        // There IS an active install — register the folder as an inactive copy.
        if (!st.RegisterInstall(resolved, Path.GetFileName(resolved)))
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgInstallCopyExistsTitle"),
                Strings.Format("DlgInstallCopyExistsBody", resolved),
                ConfirmTone.Info);
            return false;
        }
        _config.Save();
        RefreshActiveModBanner();
        return true;
    }

    /// <summary>
    /// On-demand broad search for an existing install of <paramref name="profile"/>
    /// across likely game locations (Steam libraries, Program Files, drive roots),
    /// for when auto-detection didn't find a WoL install that's actually there.
    /// Runs OFF the UI thread; adopts the first match (near-AoE3 roots are searched
    /// first, so it's the most likely "main" install) and re-checks. Content-gated
    /// (probe + marker via <see cref="LooksLikeModInstall"/>), so it can never
    /// mistake vanilla AoE3 for WoL.
    /// </summary>
    /// <summary>
    /// Show the hero "Search for my install" affordance only when it makes sense:
    /// an isolated-folder mod (WoL) that isn't the stock game. Called from the
    /// not-installed branches of <c>ApplyCheckResult</c>.
    /// </summary>
    private void MaybeShowSearchInstall()
    {
        var p = _updateService.Profile;
        DashboardSearchInstallButton.Visibility =
            (!p.IsStockGame && p.InstallType == ModInstallType.IsolatedFolder)
                ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DashboardSearchInstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (HarnessMode.Active)
        {
            HarnessMode.Block("folder picker");
            return;
        }
        BrowseButton_Click(sender, e);
    }

    /// <summary>
    /// Low-disk-space guard for Repair (which re-downloads the payload but does
    /// NOT clone AoE3, so the requirement is small). Returns true to proceed:
    /// enough space (or unknown → don't cry wolf) proceeds silently; short space
    /// prompts a warn-but-allow confirm. False only when the user declines — the
    /// caller then aborts via OperationCanceledException (handled as a cancel).
    /// </summary>
    private bool ConfirmRepairSpaceOk(string installPath, long payloadBytes)
    {
        // BOTH volumes. This used to look only at the install folder — where a repair barely
        // writes: InstallModOnlyAsync downloads and extracts the multi-GB payload into
        // AppPaths.InstallTempRoot. Someone with the game on D: and %TEMP% on a small C: got no
        // warning at all, which is precisely the case the warning exists for.
        var tempNeed = Services.DiskSpaceService.RepairTempRequirement(
            payloadBytes, OperatingService.Profile.DirectPayloadInstall);
        DiagnosticLog.Write(
            $"Repair space: payload {(payloadBytes > 0 ? FormatBytes(payloadBytes) : "size unknown")}, " +
            $"temp needs {FormatBytes(tempNeed)}.");
        var shortfall = Services.DiskSpaceService.Check(
            installPath, Services.DiskSpaceService.OverlayHeadroomBytes,
            Services.AppPaths.InstallTempRoot, tempNeed);
        if (shortfall == null) return true;

        return ConfirmLowSpace(shortfall, "DiskSpaceConfirmRepairBody");
    }

    /// <summary>
    /// The payload's size: what the release listing already said, else a HEAD per part (a WolPatcher
    /// payload's urls carry no size). -1 when any part is unknown — the caller then keeps the old
    /// fixed allowance rather than warning against a number it made up.
    /// </summary>
    private static async Task<long> MeasurePayloadBytesAsync(PayloadResolution payload)
    {
        if (payload.TotalBytes > 0) return payload.TotalBytes;
        var parts = await MeasurePartSizesAsync(payload);
        return parts == null ? -1 : parts.Sum();
    }

    /// <summary>Each part's size (one HEAD per part, a single-asset listing size reused), or null.</summary>
    private static async Task<long[]?> MeasurePartSizesAsync(PayloadResolution payload)
    {
        if (payload.Urls.Length == 1 && payload.TotalBytes > 0) return new[] { payload.TotalBytes };
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var probe = new DownloadService(http);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var sizes = new long[payload.Urls.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                sizes[i] = await probe.TryGetRemoteSizeAsync(payload.Urls[i], cts.Token);
                if (sizes[i] <= 0) return null;
            }
            return sizes;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// SHADOW of the granular restore (Fase 4, see <see cref="Services.Repair.GranularPlanner"/>):
    /// reads the payload's central directory over range requests and LOGS what a per-file restore of
    /// <paramref name="damaged"/> would have fetched, beside the full download this repair is about
    /// to make. It changes nothing — the numbers from real repairs are what decides whether the
    /// restore may ever act. Bounded (30 s) and best-effort: any failure is one log line.
    /// </summary>
    private sealed record GranularAttempt(
        Services.Repair.GranularPlan Plan, Services.Repair.RemotePayloadIndex.PartReader Reader);

    private static async Task<GranularAttempt?> PlanGranularAsync(
        PayloadResolution payload, IReadOnlyList<string> damaged, InstallManifest manifest,
        ModProfile profile, string installPath, bool translationActive, long fullBytes)
    {
        try
        {
            var sizes = await MeasurePartSizesAsync(payload);
            if (sizes == null)
            {
                DiagnosticLog.Write("Granular shadow: part sizes unknown — skipped.");
                return null;
            }
            var reader = new Services.Repair.RemotePayloadIndex.PartReader(payload.Urls, sizes);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var entries = await Services.Repair.RemotePayloadIndex.TryReadAsync(reader.ReadAsync, reader.Total, cts.Token);
            if (entries == null)
            {
                DiagnosticLog.Write("Granular shadow: the payload's directory could not be read — skipped.");
                return null;
            }

            var owned = AddonOwnership.Load(installPath).Values.SelectMany(v => v);
            var plan = Services.Repair.GranularPlanner.Plan(entries, damaged, manifest.FileHashes,
                Services.Repair.GranularPlanner.Excluded(profile, owned, translationActive));
            var byVerdict = plan.Items.GroupBy(i => i.Verdict)
                .Select(g => $"{g.Key}={g.Count()}");
            DiagnosticLog.Write(
                $"Granular shadow ({sw.ElapsedMilliseconds} ms, {entries.Count} payload entries): " +
                $"{plan.Coverable}/{plan.Items.Count} damaged file(s) restorable on their own, " +
                $"~{FormatBytes(plan.EstimatedBytes)} vs the full {(fullBytes > 0 ? FormatBytes(fullBytes) : "download")}. " +
                string.Join(", ", byVerdict));
            foreach (var item in plan.Items.Where(i => i.Verdict != Services.Repair.GranularVerdict.Coverable).Take(30))
                DiagnosticLog.Write($"  granular: {item.Path} -> {item.Verdict}");
            return new GranularAttempt(plan, reader);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Granular shadow failed (harmless): {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Warn before applying the WoL patch chain when a disk is too tight for it.
    ///
    /// <para>This flow had no check at all, and it is the heaviest download the launcher does —
    /// several GB across two volumes: the <c>.tar.xz</c> archives stage in
    /// <see cref="Services.AppPaths.InstallTempRoot"/> while each patch's rollback backup is
    /// written INSIDE the install folder.</para>
    ///
    /// <para>The requirement is EXACT rather than estimated: the manifest already carries every
    /// download's size, so unlike the install estimate there is nothing to guess. The temp side
    /// is doubled because each archive is extracted beside itself.</para>
    /// </summary>
    private bool ConfirmUpdateSpaceOk(string? installPath, IReadOnlyList<DownloadInfo>? downloads)
    {
        if (downloads == null || downloads.Count == 0) return true;

        long total = 0;
        foreach (var d in downloads) total += Math.Max(0, d.Size);
        if (total <= 0) return true;   // a manifest without sizes — nothing to check against

        var shortfall = Services.DiskSpaceService.Check(
            installPath, total, Services.AppPaths.InstallTempRoot, total * 2);
        if (shortfall == null) return true;

        return ConfirmLowSpace(shortfall, "DiskSpaceConfirmDownloadBody");
    }

    /// <summary>
    /// Warn before a delta patch when a disk is too tight for it, and CANCEL the update when the
    /// user declines — by throwing, which <see cref="DeltaPatchService.TryPrepareStepAsync"/>
    /// passes through untouched.
    ///
    /// <para>This closed a real hole rather than adding a nicety: <c>RepairInstallAsync</c> only
    /// calls <see cref="ConfirmRepairSpaceOk"/> inside its <c>if (!deltaApplied)</c> branch, so a
    /// delta that SUCCEEDED downloaded, backed up and extracted without any space check ever
    /// running. It is also the one path here whose requirement is an estimate — the descriptor
    /// carries no uncompressed size, hence the documented factors on
    /// <see cref="Services.DiskSpaceService"/>.</para>
    /// </summary>
    private bool ConfirmDeltaSpaceOk(string installPath, long compressedBytes)
    {
        if (compressedBytes <= 0) return true;   // no size published — don't guess, don't warn

        // GetTempPath(), not AppPaths.InstallTempRoot: the delta writes its zip and its rollback
        // backup straight to the temp ROOT. Same volume today, but naming the path it actually
        // uses keeps this honest if that ever changes.
        var shortfall = Services.DiskSpaceService.Check(
            installPath, compressedBytes * Services.DiskSpaceService.DeltaInstallFactor,
            System.IO.Path.GetTempPath(),
            compressedBytes * Services.DiskSpaceService.DeltaTempFactor);
        if (shortfall == null) return true;

        if (ConfirmLowSpace(shortfall, "DiskSpaceConfirmDownloadBody")) return true;
        throw new OperationCanceledException();
    }

    /// <summary>
    /// The shared "not enough room, carry on anyway?" prompt. Warn-but-allow, like every other
    /// disk-space check here — the estimate is conservative, so blocking would refuse installs
    /// that would have worked. Delegates to <see cref="DiskSpacePrompt"/>, which the translation,
    /// addon and Radmin flows use too — they live in other windows, so the prompt can't stay
    /// private here.
    /// </summary>
    private bool ConfirmLowSpace(Services.DiskSpaceShortfall shortfall, string bodyKey)
    {
        // An automatic mod update never opens a window: low on space means "not now".
        if (_automaticOperation)
        {
            DiagnosticLog.Write($"Automatic update: short on disk ({shortfall.Drive}); not asking, not downloading.");
            return false;
        }
        return DiskSpacePrompt.ConfirmOrCancel(this, shortfall, bodyKey);
    }

    private async Task SearchInstallAsync(ModProfile profile)
    {
        if (_isBusy || profile.IsStockGame) return;

        List<string> hits;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            // User-initiated: keep the THOROUGH scan (default includeDriveRoots:true
            // + full cap) — a broad scan is expected when the user explicitly asks
            // to find their install. The AUTOMATIC startup scan
            // (UpdateService.BroadFallbackScan) is the conservative one that skips
            // whole-drive enumeration.
            hits = await Task.Run(() =>
                ModInstallScanner.FindBroad(profile, maxDepth: 3)
                    .Where(p => LooksLikeModInstall(p, profile))
                    .Select(p => p.TrimEnd('\\', '/'))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(20)
                    .ToList());
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"SearchInstall for '{profile.Id}' failed: {ex.Message}");
            hits = new List<string>();
        }
        finally
        {
            System.Windows.Input.Mouse.OverrideCursor = null;
        }

        if (hits.Count == 0)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("SearchInstallButton"),
                Strings.Format("SearchInstallNotFound", profile.DisplayName),
                ConfirmTone.Info);
            return;
        }

        var chosen = hits[0];
        var st = _config.GetActiveState();
        st.OtherInstalls.RemoveAll(i => ModState.PathEquals(i.InstallPath, chosen));
        st.InstallPath = chosen;
        _config.Save();
        InvalidateActiveModCheckCache();
        await CheckAsync();
        _modPropertiesDialog?.RefreshData();

        // If several installs turned up, tell the user they can pick a specific
        // one via "Change mod folder" — we adopted the most likely.
        var body = hits.Count == 1
            ? Strings.Format("SearchInstallFound", chosen)
            : Strings.Format("SearchInstallFoundMultiple", chosen, hits.Count - 1);
        ThemedConfirmDialog.Notice(this,
            Strings.Get("SearchInstallButton"),
            body,
            ConfirmTone.Info);
    }

    // ------------------------------------------------------------------------
    // Update flow
    // ------------------------------------------------------------------------

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_modIsInstalled)
        {
            await InstallAsync();
        }
        else if (GitHubUpdateAvailable())
        {
            // GitHubReleases update: re-overlay the approved release (download +
            // extract on top, now WITH file deletion — delete.lst + auto net-new).
            // Same engine as Repair, surfaced as a dedicated Update action.
            if (!EnsureGameNotRunning() || !MayLeaveTestVersion()) return;
            await RepairInstallAsync(asUpdate: true);
        }
        else if (_pendingDownloads.Count > 0)
        {
            if (!EnsureGameNotRunning()) return;
            await ApplyUpdateWithElevationCheckAsync();
        }
        else
        {
            // User pressed the refresh action — force a fresh manifest fetch
            // rather than replaying whatever's cached.
            InvalidateActiveModCheckCache();
            await CheckAsync();
        }
    }

    /// <summary>
    /// True when a GitHubReleases mod has an update pending: the installed tag
    /// (<see cref="UpdateService.CurrentVersion"/>) differs from the catalog's
    /// approved tag (<see cref="UpdateService.LatestVersion"/>). WolPatcher and
    /// the other mechanisms always return false (they use the pending-downloads
    /// path or have no auto-update).
    /// </summary>
    private bool GitHubUpdateAvailable()
    {
        if (_updateService.Profile.UpdateMechanism != ModUpdateMechanism.GitHubReleases)
            return false;
        var cur = _updateService.CurrentVersion?.Ver;
        var latest = _updateService.LatestVersion?.Ver;
        return !string.IsNullOrEmpty(cur) && !string.IsNullOrEmpty(latest)
            && !string.Equals(cur, latest, StringComparison.OrdinalIgnoreCase);
    }

    private async void VerifyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_modIsInstalled || string.IsNullOrEmpty(_updateService.InstallPath))
        {
            SetStatus(Strings.Get("StatusNotInstalled"));
            return;
        }

        if (_isBusy) return;

        // The deep (hash) pass can take minutes on a multi-GB install, so Verify
        // is now CANCELLABLE and shows live per-file progress (current file,
        // speed, ETA). The panel turns Completed (green) when clean or Error (red)
        // with the Retry button wired to RepairInstallAsync. Pause makes no sense
        // for a read-only scan, so its button is hidden for this operation.
        SetBusy(true);
        _operatingCts = new CancellationTokenSource();
        ShowDownloadControls(true);
        ProgressPanelControl.PauseButton.Visibility = Visibility.Collapsed;
        StartProgressPanel(
            ProgressOperation.Verify,
            title: Strings.Format("ProgressTitleVerifying", _updateService.Profile.DisplayName),
            subtitle: Strings.Get("ProgressSubVerifying"),
            bar1Label: "ProgressBarVerify",
            bar2Label: "ProgressBarProcess",
            retry: () => RepairInstallAsync());
        ProgressPanelControl.PatchProgress.IsIndeterminate = true;
        ProgressPanelControl.OverallProgress.IsIndeterminate = true;
        SetStatus(Strings.Get("StatusVerifying"));

        try
        {
            var verifyProfile = _updateService.Profile;
            var speed = new SpeedTracker();
            // Per-file hashing reports real progress; the first tick flips the bars
            // to determinate. Old installs (no FileHashes) emit no ticks and stay
            // indeterminate for the quick structural spot-check.
            var verifyProgress = new Progress<VerifyService.VerifyProgress>(p =>
            {
                if (p.Total <= 0) return;
                ProgressPanelControl.PatchProgress.IsIndeterminate = false;
                ProgressPanelControl.OverallProgress.IsIndeterminate = false;
                double pct = 100.0 * p.Done / p.Total;
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value = pct;
                if (!string.IsNullOrEmpty(p.CurrentFile))
                    ProgressPanelControl.LblCurrentPatch.Text = p.CurrentFile;
                if (p.BytesTotal > 0)
                {
                    speed.Sample(p.BytesDone);
                    ProgressPanelControl.PatchBytesText.Text =
                        $"{FormatBytes(p.BytesDone)} / {FormatBytes(p.BytesTotal)}";
                    var eta = speed.EstimateTimeRemaining(p.BytesTotal - p.BytesDone);
                    ProgressPanelControl.EtaText.Text = eta.HasValue
                        ? Strings.Format("ProgressEta", FormatDuration(eta.Value)) : "";
                    ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                        ? Strings.Format("ProgressSpeed", FormatBytes((long)speed.BytesPerSecond)) : "";
                }
                else
                {
                    ProgressPanelControl.PatchBytesText.Text = $"{p.Done} / {p.Total}";
                }
            });
            var token = _operatingCts!.Token;
            // The SAME diagnosis Repair runs (IntegrityService), so the two can never disagree:
            // what Verify calls damaged, Repair acts on, and what Repair cannot fix Verify names.
            var diagnoseOptions = DiagnoseOptionsFor(verifyProfile);
            var verifyPath = _updateService.InstallPath!;
            var report = await Task.Run(
                () => IntegrityService.Diagnose(verifyPath, verifyProfile, diagnoseOptions, verifyProgress, token), token);
            ProgressPanelControl.PatchProgress.IsIndeterminate = false;
            ProgressPanelControl.OverallProgress.IsIndeterminate = false;
            ProgressPanelControl.PatchProgress.Value = 100;
            ProgressPanelControl.OverallProgress.Value = 100;

            if (report.IsHealthy)
            {
                SetStatus(Strings.Format("StatusVerifyOk", report.FilesChecked));
                ShowProgressCompleted("ProgressTitleCompleted",
                    Strings.Format("StatusVerifyOk", report.FilesChecked));
                return;
            }

            var problems = report.Findings.Select(IntegrityService.FormatLine).ToList();
            int totalProblems = problems.Count;
            // What a re-lay will actually cost depends on whether Repair may restore single files;
            // the generic text promises a full re-download, which is false when it can.
            var relayBodyKey = Services.Repair.IncrementalDownloads.VerifyRelayBodyKey(GranularRestoreEnabled);

            SetStatus(Strings.Format("StatusVerifyMissing", totalProblems,
                string.Join(", ", problems.Take(10))));
            DiagnosticLog.Write($"Verification: {totalProblems} problems found:");
            foreach (var p in problems) DiagnosticLog.Write($"  {p}");

            // Surface as an Error in the panel — Retry calls Repair, which reads the same verdict.
            // The message says what Repair will actually be able to do about it.
            var verdict = IntegrityMessage(report, verifyProfile) ?? Strings.Format(relayBodyKey, totalProblems);
            ShowProgressError(verdict);
            ShowVerifyResultToast(verifyProfile.Id, totalProblems, IntegrityCardText(report, verifyProfile), problems);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Strings.Get("StatusCancelledUpdate"));
            ShowProgressCancelled();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Verify failed: {ex}");
            ShowProgressError(ex.Message);
        }
        finally
        {
            SetBusy(false);
            ShowDownloadControls(false);
            // Restore the Pause button for future download operations.
            ProgressPanelControl.PauseButton.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// Walk a planned chain of delta patches. Returns the tag the install ACTUALLY reached —
    /// <paramref name="startTag"/> when nothing applied, the target on full success, or an
    /// intermediate tag on partial success. The caller compares it against the target and does the
    /// full re-overlay when they differ, which is valid from any intermediate state.
    ///
    /// <para><b>PER-HOP COMMIT is the invariant this method exists to enforce.</b> After every
    /// applied hop the manifest (written by <see cref="NativeInstallService.ApplyGitHubDeltaAsync"/>)
    /// AND <see cref="ModState.LastKnownVersion"/> name that hop's tag, before the next hop starts.
    /// Two things depend on it: a chain that dies at hop 3 leaves a coherent, identifiable install
    /// at hop 2 instead of files and manifest disagreeing, and each hop's pre-verification runs
    /// against a real, freshly written manifest rather than a predicted state — which is what makes
    /// transitive verification unnecessary. The WoL pipeline re-stamps only at the END of its chain
    /// and that is its known weakness; this is deliberately not a copy of it.</para>
    ///
    /// <para><b>Nothing about the plan is persisted.</b> Resumability is by recomputation: the next
    /// run identifies the installed version and plans a shorter chain from there.</para>
    /// </summary>
    private async Task<string> ApplyGitHubPatchChainAsync(
        NativeInstallService nativeInstaller, string installPath, string startTag,
        IReadOnlyList<DeltaChainPlanner.PlanStep> patchSteps,
        IProgress<string>? statusProgress, IProgress<InstallPhase>? phaseProgress)
    {
        var profile = OperatingService.Profile;
        var covered = profile.Translations?.CoveredFiles;
        var reached = startTag;

        for (int i = 0; i < patchSteps.Count; i++)
        {
            var step = patchSteps[i];
            if (!string.Equals(step.FromTag, reached, StringComparison.OrdinalIgnoreCase)) break;

            phaseProgress?.Report(InstallPhase.Download);
            statusProgress?.Report(patchSteps.Count == 1
                ? Strings.Get("StatusDeltaChecking")
                : Strings.Format("StatusDeltaCheckingStep", i + 1, patchSteps.Count));

            // Re-read EVERY hop: the base state is whatever the previous hop just committed.
            var manifest = InstallManifest.TryLoad(installPath);
            var prepared = await DeltaPatchService.TryPrepareStepAsync(
                step, reached, installPath, manifest, covered, _operatingCts!.Token);
            if (prepared == null) break;

            DiagnosticLog.Write(
                $"Delta hop {i + 1}/{patchSteps.Count}: {prepared.Descriptor.FromTag} -> " +
                $"{prepared.Descriptor.ToTag} ({prepared.Descriptor.Changed.Count} changed) for {profile.Id}.");

            phaseProgress?.Report(InstallPhase.Extract);
            statusProgress?.Report(patchSteps.Count == 1
                ? Strings.Get("StatusDeltaApplying")
                : Strings.Format("StatusDeltaApplyingStep", i + 1, patchSteps.Count));

            // Drive the dashboard bar off the (small) extraction.
            var xp = new Progress<ArchiveExtractProgress>(p =>
            {
                if (p.BytesTotal <= 0) return;
                double frac = Math.Clamp((double)p.BytesRead / p.BytesTotal, 0, 1);
                ProgressPanelControl.PatchProgress.Value = 100.0 * frac;
                ProgressPanelControl.OverallProgress.Value = 100.0 * frac;
                ProgressPanelControl.PatchBytesText.Text = $"{p.BytesRead} / {p.BytesTotal}";
            });

            bool ok;
            try
            {
                ok = await nativeInstaller.ApplyGitHubDeltaAsync(
                    profile, step.ToTag, prepared, installPath, statusProgress, xp, _operatingCts!.Token);
            }
            finally
            {
                try { if (System.IO.File.Exists(prepared.LocalZipPath)) System.IO.File.Delete(prepared.LocalZipPath); }
                catch { /* best-effort temp cleanup */ }
            }
            if (!ok) break;

            // ---- commit this hop before the next one starts ----
            var st = _config.GetState(profile.Id);
            st.LastKnownVersion = step.ToTag;
            _config.Save();
            reached = step.ToTag;
        }

        if (!string.Equals(reached, startTag, StringComparison.OrdinalIgnoreCase)
            && patchSteps.Count > 0
            && !string.Equals(reached, patchSteps[^1].ToTag, StringComparison.OrdinalIgnoreCase))
        {
            DiagnosticLog.Write(
                $"Delta chain stopped early at '{reached}' (target '{patchSteps[^1].ToTag}'); " +
                "the install is coherent at that version and the full path takes over.");
        }

        return reached;
    }

    /// <summary>
    /// Repairs the installation by re-downloading the WoL payload and
    /// re-copying the mod files over the existing install.
    /// </summary>
    /// <summary>
    /// Re-applies the install's enabled addons after a full overlay re-lay.
    ///
    /// Best-effort: a cosmetic overlay failing to come back must never turn a
    /// successful repair into a failed one, so every failure is logged rather
    /// than surfaced. Runs BEFORE the success branch reports "repaired" so the
    /// state the user is told about is the final one.
    /// </summary>
    /// <summary>
    /// Lays the mod's user-data skeleton into <c>Documents\My Games\&lt;mod&gt;</c> — copy-if-absent,
    /// never overwriting a file the player already has there.
    ///
    /// <para>Best-effort, exactly like the addon re-apply it sits beside: a mod that installed
    /// perfectly well must not report a failed install because a seed could not be fetched, and
    /// Repair runs the whole thing again. The service itself skips the network entirely once the
    /// manifest says the seed is complete, which is what keeps repeat repairs free.</para>
    /// </summary>
    private async Task ApplyUserDataPayloadAsync(string installPath, ModProfile profile, string releaseTag)
    {
        if (profile == null || string.IsNullOrWhiteSpace(profile.UserDataPayload)) return;
        try
        {
            var result = await UserDataPayloadService.ApplyAsync(
                profile, _config, installPath, releaseTag,
                new Progress<string>(SetStatus), _operatingCts?.Token ?? default);
            DiagnosticLog.Write(
                $"User-data payload for '{profile.Id}': {result.Status} " +
                $"({result.FilesCreated} created, {result.FilesSkipped} already present, " +
                $"{result.DirsCreated} folder(s)).");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"User-data payload for '{profile.Id}' failed (non-fatal): {ex.Message}");
        }
    }

    /// <param name="relaid">
    /// The install-relative files this operation re-laid. When known, only addon files among them
    /// are re-applied and re-based (<see cref="AddonService.ReapplyRelaidAsync"/>); null means a
    /// path that does not report what it wrote, which keeps the old whole-addon re-apply.
    /// </param>
    private async Task ReapplyAddonsAfterOverlayAsync(
        string installPath, ModProfile profile, IReadOnlyCollection<string>? relaid = null)
    {
        try
        {
            var enabled = _config.GetState(profile.Id).EnabledAddons;
            if (enabled == null || enabled.Count == 0) return;

            SetStatus(Strings.Get("StatusReapplyingAddons"));
            if (relaid != null)
                await AddonService.ReapplyRelaidAsync(
                    installPath, enabled.ToList(), relaid, AddonStore.ResolveAsync, profile);
            else
                await AddonService.ReapplyAllAsync(
                    installPath, enabled.ToList(), AddonStore.ResolveAsync, profile);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Post-repair addon re-apply failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Tells the player, once at launch, that the last repair or update of the active install
    /// never finished (see <see cref="Services.OperationJournal"/>): its files may be a mix of two
    /// versions under the old record, which PLAY would launch without complaint. Offers the
    /// repair; a repair that finds the install intact clears the entry too.
    /// </summary>
    private void MaybeWarnInterruptedOperation()
    {
        try
        {
            var profile = _updateService.Profile;
            var path = _updateService.InstallPath;
            if (profile.IsStockGame || string.IsNullOrEmpty(path)) return;
            if (!Directory.Exists(path)) { Services.OperationJournal.Clear(path); return; }

            var open = Services.OperationJournal.TryGetOpen(path);
            if (open == null || !string.Equals(open.ModId, profile.Id, StringComparison.OrdinalIgnoreCase)) return;

            DiagnosticLog.Write(
                $"Interrupted {open.Operation} detected for '{profile.Id}' at '{path}' (started {open.StartedUtc:u}).");
            ShowAppToast(new Controls.AppToast.ToastOptions(
                Tone: Controls.AppToast.ToastTone.Warn,
                Icon: Controls.AppToast.ToastIcon.Warn,
                Title: Strings.Get(open.Operation == "update" ? "InterruptedUpdateTitle" : "InterruptedOperationTitle"),
                Body: Strings.Format("InterruptedOperationBody", profile.DisplayName),
                Actions: new[]
                {
                    new Controls.AppToast.ToastAction(Strings.Get("InterruptedOperationRepair"), Controls.AppToast.ToastButton.Action,
                        () => { BringToForeground(); _ = RepairInstallAsync(); }),
                },
                AutoDismissMs: 30000,
                // The player's own operation, and this card is the only notice there is.
                Cause: Services.ToastCause.Answer,
                ModId: profile.Id));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Interrupted-operation check failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Re-applies the player's active translation after a PLAIN repair re-laid the overlay in
    /// canonical English. No compatibility decision: the install is at the same version the pack
    /// was applied to (a player who force-applied a pack keeps it). Best-effort — a translation
    /// can never fail a repair.
    /// </summary>
    private void ReapplyActiveTranslationAfterRepair(string installPath, ModProfile profile)
    {
        try
        {
            var state = _config.GetState(profile.Id);
            var activeId = state.ActiveTranslationId;
            if (string.IsNullOrEmpty(activeId)) return;
            if (profile.Translations == null)
            {
                // A mod that takes no translations can't have one active; the note is stale.
                state.ClearActiveTranslation();
                _config.Save();
                return;
            }

            var ts = TranslationService.ForProfile(installPath, profile);
            if (ts.GetInstalled(activeId) == null)
            {
                // Nothing to re-apply, and the repair just laid English: the "in use" note would
                // otherwise outlive the language it names.
                if (ts.AssessApplied(activeId) == TranslationAppliedState.NotApplied)
                {
                    state.ClearActiveTranslation();
                    _config.Save();
                }
                DiagnosticLog.Write($"Translation '{activeId}' is active but its pack is gone; not re-applied after repair.");
                return;
            }
            var apply = ts.Apply(activeId);
            DiagnosticLog.Write(apply.Success
                ? $"Translation '{activeId}' re-applied after repair."
                : $"Translation re-apply after repair failed: {apply.ErrorMessage}");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Translation re-apply after repair failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Bell entry for a finished <see cref="RepairInstallAsync"/> run, worded for what the
    /// user actually asked for.
    ///
    /// <para><b>An update gets <c>UpdateFinished</c>; a version pick and a repair get
    /// <c>Installed</c>.</b> Not interchangeable: "Actualización completada" would be a
    /// lie after a DOWNGRADE through the version picker. The kind only drives the icon
    /// badge, the success sound and the click target — identical for all three — so the
    /// wording is what distinguishes them, and no new enum value is needed.</para>
    ///
    /// <para><b>Dedup is bypassed</b> for the update case: the user performed this, so it
    /// must answer even when that version already belled once (installing 19, then
    /// updating back to 24, is exactly how the silence was reported). The reconciliation
    /// backstop keeps its dedup — it runs on every check and has to stay idempotent.</para>
    /// </summary>
    /// <param name="intact">
    /// True when a plain repair found nothing damaged and re-laid nothing. No bell then:
    /// the status line already says there was nothing to repair, and a history entry for
    /// an operation that changed no files is noise.
    /// </param>
    private void RaiseRepairFinishedBell(
        bool asUpdate, string? targetReleaseTag, string laidDownVersion, bool intact,
        InstallCompletion installContext = InstallCompletion.None)
    {
        var profile = OperatingService.Profile;
        var version = string.IsNullOrEmpty(laidDownVersion) ? "?" : laidDownVersion;

        // Reached as the tail of a fresh install that landed on a baseline and chained up from
        // there. The user asked to INSTALL; "Actualización completada" would describe something
        // they never did. Same rule as the version-pick case below, one step further out.
        if (installContext != InstallCompletion.None)
        {
            RaiseInstalledBell(OperatingService, installContext == InstallCompletion.Copy, version);
            return;
        }

        if (targetReleaseTag != null)
        {
            _notifications.RaiseInstalled(
                profile.Id, version,
                NoticeText.Of("NotifVersionInstalledTitle"),
                NoticeText.Of("NotifVersionInstalledBody", profile.DisplayName, version));
            return;
        }

        if (asUpdate)
        {
            _notifications.RaiseUpdateFinished(
                profile.Id, version,
                NoticeText.Of("NotifUpdateFinishedTitle"),
                NoticeText.Of("NotifUpdateFinishedBody", profile.DisplayName, version),
                bypassDedup: true);
            return;
        }

        if (intact) return;

        _notifications.RaiseInstalled(
            profile.Id, version,
            NoticeText.Of("NotifRepairFinishedTitle"),
            NoticeText.Of("NotifRepairFinishedBody", profile.DisplayName));
    }

    private async Task RepairInstallAsync(
        bool asUpdate = false, string? targetReleaseTag = null,
        InstallCompletion installContext = InstallCompletion.None,
        UpdateService? target = null)
    {
        if (_isBusy) return;
        // The mod this repair or update is FOR: the one on screen, or one the automatic update
        // picked (a mod that is not open). Every read below goes through it, never _updateService.
        var svc = target ?? _updateService;
        var previousOperating = _operatingService;
        _operatingService = svc;
        try
        {
            await RepairInstallCoreAsync(svc, asUpdate, targetReleaseTag, installContext, target);
        }
        finally
        {
            _operatingService = previousOperating;
        }
    }

    private async Task RepairInstallCoreAsync(UpdateService svc, bool asUpdate, string? targetReleaseTag,
        InstallCompletion installContext, UpdateService? target)
    {
        // The mod on screen, or another one — only the screen's own mod refreshes the screen after.
        bool displayed = string.Equals(svc.Profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase);
        if (Services.HarnessMode.BlockOutsideSandbox(
                $"repair {svc.Profile.Id} asUpdate={asUpdate}", svc.InstallPath)) return;
        bool updated = false;

        // The ONE eligibility gate. The visible entry points (Mod Properties' Repair button, the
        // Verify panel's Retry, the dashboard) all reach this method directly, so the check has
        // to live here rather than on a menu item. See RepairEligibility.
        {
            var gateProfile = svc.Profile;
            var gatePath = svc.InstallPath;
            var gateManifestOwner = string.IsNullOrEmpty(gatePath)
                ? null
                : Services.Repair.RepairEligibility.ReadManifestModId(gatePath);
            var refusal = Services.Repair.RepairEligibility.Evaluate(
                gateProfile,
                !string.IsNullOrEmpty(gatePath) && Directory.Exists(gatePath),
                gateManifestOwner);
            if (refusal != Services.Repair.RepairRefusal.None)
            {
                DiagnosticLog.Write($"Repair refused for '{gateProfile.Id}': {refusal} (manifest owner '{gateManifestOwner}').");
                switch (refusal)
                {
                    case Services.Repair.RepairRefusal.NotInstalled:
                        SetStatus(Strings.Get("StatusNotInstalled")); break;
                    case Services.Repair.RepairRefusal.NotLauncherInstallable:
                        SetStatus(Strings.Get("StatusRepairRefusedNotInstallable")); break;
                    case Services.Repair.RepairRefusal.ForeignManifest:
                        SetStatus(Strings.Format("StatusRepairRefusedForeign", gateManifestOwner ?? "?")); break;
                }
                return;
            }
        }

        // Can this mod be installed at all? DelegatedExternal / Manual mods and a misconfigured
        // github block surface "no install URL" here — the menu gating in ApplyMenuVisibility
        // hides Repair for them anyway, this is just belt-and-braces.
        //
        // The ACTUAL asset is resolved later, immediately before each full download
        // (EnsurePayloadAsync). Resolving it here used to abort the whole run for a release that
        // ships only patches — which is exactly the case the chain below exists to serve.
        if (!CanResolvePayload(svc)) return;

        PayloadResolution? payload = null;

        // The version a PLAIN repair re-lays for a GitHubReleases mod: the one the player has,
        // not the effective tag (see RepairPolicy.PickTarget). Null = the effective tag, as
        // before. Deliberately NOT targetReleaseTag: that one means "the user picked a version"
        // and would auto-pin the mod.
        string? repairTag = null;

        // Memoized: the two full-download sites below may both be reached in one run, and the
        // GitHub asset lookup is a rate-limited API call. targetReleaseTag (GitHubReleases only)
        // installs a user-chosen version; null keeps the default effective-tag behaviour.
        // Returns null when resolution failed — the caller bails, as it did when this was eager.
        async Task<PayloadResolution?> EnsurePayloadAsync()
            => payload ??= await ResolvePayloadUrlsAsync(svc, overrideTag: targetReleaseTag ?? repairTag);

        // What a full re-lay of this payload lays down. A WolPatcher snapshot knows its own version;
        // the fallback is the old guess — the version DETECTED before the repair, which is older than
        // the snapshot whenever the install was behind it, so recognition re-applied patches the
        // snapshot already contains.
        string LaidVersionFor(PayloadResolution p)
            => !string.IsNullOrEmpty(p.Version)
                ? p.Version!
                : ResolveInstallVersion(svc, overrideTag: targetReleaseTag ?? repairTag);

        // Decides repairTag. False = the player declined a version change, or the target could
        // not be settled; nothing has been written at that point.
        async Task<bool> ResolvePlainRepairTargetAsync()
        {
            var profile = svc.Profile;
            if (profile.UpdateMechanism != ModUpdateMechanism.GitHubReleases || profile.GitHubReleases == null)
                return true;

            var gh = profile.GitHubReleases;
            var manifestNow = InstallManifest.TryLoad(svc.InstallPath!);
            var installed = manifestNow != null && InstallIdentity.BelongsTo(manifestNow, profile)
                            && !string.IsNullOrWhiteSpace(manifestNow.Version)
                ? manifestNow.Version
                : _config.GetState(profile.Id).LastKnownVersion;
            var effective = EffectiveGitHubTag(profile);
            bool external = !string.IsNullOrWhiteSpace(gh.ExternalAssetUrlTemplate);

            bool graphKnown = false, installedHasFull = false;
            if (!external && !string.IsNullOrWhiteSpace(installed)
                && !string.Equals(installed.Trim(), effective, StringComparison.OrdinalIgnoreCase))
            {
                var graph = await new GitHubReleaseDownloader()
                    .ListReleaseGraphAsync(gh.SourceRepo, _operatingCts!.Token);
                graphKnown = graph.Count > 0;
                var release = graph.FirstOrDefault(r =>
                    string.Equals(r.Tag, installed.Trim(), StringComparison.OrdinalIgnoreCase));
                if (release != null)
                {
                    var names = release.Assets.Select(a => a.Name).ToList();
                    installedHasFull =
                        GitHubReleaseDownloader.PickPayloadPartIndices(names, null, profile.UserDataPayload).Count > 0
                        || GitHubReleaseDownloader.PickAssetIndex(names, null, profile.UserDataPayload) != null;
                }
            }

            var target = Services.Repair.RepairPolicy.PickTarget(installed, effective, external, graphKnown, installedHasFull);
            DiagnosticLog.Write(
                $"Repair target for '{profile.Id}': {target.Kind} (installed '{installed}', effective '{effective}', " +
                $"external={external}, graphKnown={graphKnown}, installedHasFull={installedHasFull}).");
            switch (target.Kind)
            {
                case Services.Repair.RepairTargetKind.Installed:
                    repairTag = target.Tag;
                    return true;
                case Services.Repair.RepairTargetKind.ConfirmChange:
                    if (!ThemedConfirmDialog.Ask(this,
                        Strings.Get("DlgRepairVersionChangeTitle"),
                        Strings.Format("DlgRepairVersionChangeBody", target.From ?? "?", target.To ?? "?"),
                        Strings.Get("DlgYes"), Strings.Get("DlgNo")))
                    {
                        SetStatus(Strings.Get("StatusRepairVersionChangeDeclined"));
                        return false;
                    }
                    return true;   // effective tag, explicitly accepted
                default:
                    return true;
            }
        }

        // A corrupt download (bad zip, or a part failing its pinned SHA-256) surfaces as
        // InvalidDataException. Install already offered a fresh download for it; repair died with
        // a raw error instead, after the user had paid for the whole payload once.
        async Task<NativeInstallService.ReoverlayOutcome> RelayWithRetryAsync(
            Func<Task<NativeInstallService.ReoverlayOutcome>> run)
        {
            const int MaxAttempts = 3;
            for (int attempt = 1; ; attempt++)
            {
                try { return await run(); }
                catch (InvalidDataException ex) when (attempt < MaxAttempts)
                {
                    DiagnosticLog.Write($"Repair attempt {attempt}/{MaxAttempts} got a corrupted payload: {ex.Message}");
                    bool again = ThemedConfirmDialog.Ask(this,
     Strings.Get("DlgInstallRetryCorruptTitle"),
     Strings.Format("DlgInstallRetryCorruptBody", attempt, MaxAttempts),
     Strings.Get("DlgYes"), Strings.Get("DlgNo"), ConfirmTone.Caution);
                    if (!again) throw;

                    NativeInstallService.CleanupTempPayload();
                    payload = null;   // re-resolve: a stale SAS url may be what served the bad bytes
                    SetStatus(Strings.Format("StatusInstallRetrying", attempt + 1, MaxAttempts));
                    ProgressPanelControl.PatchProgress.Value = 0;
                    ProgressPanelControl.OverallProgress.Value = 0;
                }
            }
        }

        if (!EnsureGameNotRunning()) return;

        var installPath = svc.InstallPath!;

        SetBusy(true);
        _operatingModId = svc.Profile.Id;
        _lastOperationModId = svc.Profile.Id;
        _operatingInstallPath = svc.InstallPath;
        // A mod that is not on screen reads nothing of the screen's: switching mods meanwhile is safe.
        if (target != null) _operationIsBackgroundable = true;
        _operatingCts = new CancellationTokenSource();
        ShowDownloadControls(true);

        StartProgressPanel(
            ProgressOperation.Repair,
            title: Strings.Format(
                asUpdate ? "ProgressTitleUpdating" : "ProgressTitleRepairing",
                svc.Profile.DisplayName),
            subtitle: Strings.Get("ProgressSubVerifying"),
            bar1Label: "ProgressBarVerify",
            bar2Label: "ProgressBarRepair",
            retry: () => RepairInstallAsync(asUpdate, targetReleaseTag, target: target));
        ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("ProgressBarDownload");
        ProgressPanelControl.PatchProgress.Value = 0;
        ProgressPanelControl.OverallProgress.Value = 0;
        ProgressPanelControl.PatchBytesText.Text = "";
        ProgressPanelControl.OverallBytesText.Text = "";

        var nativeInstaller = new NativeInstallService();
        _activeNativeInstaller = nativeInstaller;
        string? antivirusBlockedFile = null;
        // What the repair did, restated after the re-check below (which would otherwise replace
        // it with "Up to date" before anybody could read it). Null on every failure path.
        string? repairResult = null;
        var journalOperation = asUpdate || targetReleaseTag != null ? "update" : "repair";
        void BeginJournal() =>
            Services.OperationJournal.Begin(journalOperation, svc.Profile.Id, installPath);

        try
        {
            var speed = new SpeedTracker();

            // Phase weights so the OverallProgress bar advances through extract +
            // overlay instead of freezing at the end of the download. Mirrors the
            // scheme InstallAsync uses (DL/Extract/Overlay), summing to 100%.
            // See InstallAsync: a direct-payload mod folds Extract into ModOverlay, so its
            // 20 points move there and the overlay handler's base stays correct.
            bool directPayload = svc.Profile.DirectPayloadInstall;
            const double weightDownload = 60;
            double weightExtract = directPayload ?  0 : 20;
            double weightOverlay = directPayload ? 40 : 20;

            var dlProgress = new Progress<DownloadProgress>(p =>
            {
                speed.Sample(p.BytesReceived);
                if (p.TotalBytes > 0)
                {
                    var eta = speed.EstimateTimeRemaining(p.TotalBytes - p.BytesReceived);
                    ProgressPanelControl.PatchProgress.Value = p.Percentage;
                    ProgressPanelControl.OverallProgress.Value = (p.Percentage / 100.0) * weightDownload;
                    ProgressPanelControl.PatchBytesText.Text = $"{p.Percentage:0.0}%";
                    ProgressPanelControl.OverallBytesText.Text = $"{FormatBytes(p.BytesReceived)} / {FormatBytes(p.TotalBytes)}";
                    ProgressPanelControl.EtaText.Text = eta.HasValue
                        ? Strings.Format("ProgressEta", FormatDuration(eta.Value))
                        : "";
                }
                else
                {
                    ProgressPanelControl.PatchBytesText.Text = FormatBytes(p.BytesReceived);
                }
                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format("ProgressSpeedDownload", FormatBytes((long)speed.BytesPerSecond))
                    : "";
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Format(
                    "StatusDownloadingInstaller", svc.Profile.DisplayName);
            });

            var statusProgress = new Progress<string>(s =>
            {
                SetStatus(s);
                ProgressPanelControl.LblCurrentPatch.Text = s;
            });

            // Extract progress — advances the bar (60→80%) while the payload ZIP
            // is decompressed, so Repair no longer looks frozen during extraction.
            var extractProgress = new Progress<NativeInstallService.ExtractProgress>(p =>
            {
                speed.Sample(p.BytesDone);
                double pct = p.BytesTotal > 0
                    ? (double)p.BytesDone / p.BytesTotal * 100.0
                    : (p.EntriesTotal > 0 ? (double)p.EntriesDone / p.EntriesTotal * 100.0 : 0);
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value = weightDownload + (pct / 100.0) * weightExtract;
                ProgressPanelControl.PatchBytesText.Text = $"{p.EntriesDone}/{p.EntriesTotal} files";
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Format("StatusExtractingPayload", p.EntriesDone, p.EntriesTotal);
                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format("ProgressSpeedExtract", FormatBytes((long)speed.BytesPerSecond))
                    : "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Overlay progress — advances the bar (80→100%) while the mod files
            // are copied on top (full re-overlay) or the damaged set is restored.
            var overlayProgress = new Progress<NativeInstallService.ModOverlayProgress>(p =>
            {
                speed.Sample(p.BytesDone);
                double pct = p.BytesTotal > 0
                    ? (double)p.BytesDone / p.BytesTotal * 100.0
                    : (p.FilesTotal > 0 ? (double)p.FilesDone / p.FilesTotal * 100.0 : 0);
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value =
                    weightDownload + weightExtract + (pct / 100.0) * weightOverlay;
                ProgressPanelControl.PatchBytesText.Text = $"{p.FilesDone}/{p.FilesTotal} files";
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Format("StatusInstallingMod", p.FilesDone, p.FilesTotal);
                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format("ProgressSpeedCopy", FormatBytes((long)speed.BytesPerSecond))
                    : "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Phase changes: reset the speed tracker at each boundary so the
            // extract/overlay speed isn't polluted by the download's byte history.
            var phaseProgress = new Progress<InstallPhase>(_ =>
            {
                speed.Reset();
                ProgressPanelControl.SpeedText.Text = "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Choose the repair strategy. A PLAIN repair (not an update, not a
            // version switch) VERIFIES FIRST: if the overlay is intact it skips the
            // multi-GB download (but still auto-continues into any pending updates
            // below); if anything is damaged it re-lays the WHOLE mod overlay (NOT a
            // granular per-file copy) so the install is restored to a complete,
            // known-good state. An update / version switch — and an old install
            // with no manifest FileHashes — go straight to the full re-overlay.
            // NOTE: this only covers the mod OVERLAY; base-game engine files
            // (cloned from AoE3) aren't in the verify set and aren't re-laid here.
            bool plainRepair = !asUpdate && targetReleaseTag == null;
            // Leaving a test version: what it covered of the base game is put back after the update.
            var testManifest = !plainRepair && TestChannel.IsTest(_config.GetState(svc.Profile.Id), _config.GetState(svc.Profile.Id).LastKnownVersion)
                ? InstallManifest.TryLoad(installPath) : null;
            var preManifest = plainRepair ? InstallManifest.TryLoad(installPath) : null;
            // True when verify found no damage: we skip the download/re-overlay AND
            // the structural recheck (the verify we just ran is the proof), but we
            // still fall through to the pending-update continuation below.
            bool intact = false;
            int intactFilesChecked = 0;
            // Set by the baseline rescue, which reinstalls from a baseline and patches up and can
            // legitimately stop short of the target, and by a full re-lay of a payload that knows
            // its own version (a WolPatcher snapshot). Every other path lands exactly on the
            // target, so the tail's usual computation is right — see where this is consumed.
            string? actuallyLaidDown = null;
            // What this run re-laid. Null with relaidUnknown=false means nothing was written;
            // relaidUnknown=true means files were written by a path that does not report them
            // (the delta chain), so the tail treats every addon file as re-laid, as before.
            NativeInstallService.ReoverlayOutcome? relayOutcome = null;
            bool relaidUnknown = false;
            // The pre-repair verdict: its findings are what the recheck hashes again.
            IntegrityReport? preReport = null;
            // Engine files put back from the player's own AoE3 (EngineRestore), and — when some
            // could not be — the sentence that says why, which beats the generic engine text.
            int engineRestored = 0;
            string? engineProblem = null;
            int baseFilesLeft = 0;
            // Base-game leftovers moved out of the way (LeftoverCleanup), and why some could not be.
            int leftoversRemoved = 0;
            string? leftoverProblem = null;
            // Files put back one by one from the payload (GranularRestore), and what that fetched.
            int granularRestored = 0;
            long granularBytes = 0;

            if (plainRepair && VerifyService.HasFileHashes(preManifest))
            {
                // ---- Verify first: is anything damaged? ----
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("ProgressBarVerify");
                var verifyProgress = new Progress<VerifyService.VerifyProgress>(t =>
                {
                    if (t.Total > 0)
                    {
                        ProgressPanelControl.PatchProgress.Value = 100.0 * t.Done / t.Total;
                        ProgressPanelControl.OverallProgress.Value = (100.0 * t.Done / t.Total) * 0.2;
                        ProgressPanelControl.PatchBytesText.Text = $"{t.Done} / {t.Total}";
                    }
                });
                SetStatus(Strings.Get("StatusVerifying"));
                var preProfile = svc.Profile;
                var preOptions = DiagnoseOptionsFor(preProfile);
                var preToken = _operatingCts!.Token;
                preReport = await Task.Run(() => IntegrityService.Diagnose(
                    installPath, preProfile, preOptions, verifyProgress, preToken));
                var route = IntegrityService.Route(preReport);
                var damaged = preReport.PathsOf(
                    IntegrityKind.Missing, IntegrityKind.Damaged, IntegrityKind.Structural);
                if (!preReport.IsHealthy)
                {
                    DiagnosticLog.Write($"Repair pre-check: {route}, {preReport.Findings.Count} finding(s):");
                    foreach (var f in preReport.Findings.Take(100))
                        DiagnosticLog.Write($"  {IntegrityService.FormatLine(f)}");
                }

                // Engine files are not in the mod's payload, so no re-lay can fix them: restore the
                // ones the player's own AoE3 holds a byte-identical copy of, before the route is
                // decided. The only other fix is reinstalling the whole mod. See EngineRestore.
                if (route is RepairRoute.EngineOnly or RepairRoute.Relay
                    && preReport.CountOf(IntegrityKind.Engine) > 0)
                {
                    var engineDamaged = preReport.PathsOf(IntegrityKind.Engine);
                    var restoreManifest = preManifest!;
                    var manualRoot = _config.Aoe3ManualPath;
                    var registered = _config.GetAllInstallPaths();
                    var outcome = await Task.Run(() => RestoreEngineFiles(
                        installPath, preProfile, restoreManifest, engineDamaged, manualRoot, registered, preToken));
                    if (outcome != null)
                    {
                        var fixedPaths = outcome
                            .Where(o => o.Result is Services.Repair.EngineRestoreResult.Restored
                                or Services.Repair.EngineRestoreResult.AlreadyGood)
                            .Select(o => o.Path)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                        engineRestored = outcome.Count(o => o.Result == Services.Repair.EngineRestoreResult.Restored);
                        if (fixedPaths.Count > 0)
                        {
                            preReport = preReport with
                            {
                                Findings = preReport.Findings
                                    .Where(f => !(f.Kind == IntegrityKind.Engine && fixedPaths.Contains(f.Path)))
                                    .ToList(),
                            };
                            route = IntegrityService.Route(preReport);
                        }
                        int inUse = outcome.Count(o => o.Result == Services.Repair.EngineRestoreResult.InUse);
                        int unproven = outcome.Count(o => o.Result is Services.Repair.EngineRestoreResult.NoSource
                            or Services.Repair.EngineRestoreResult.Failed);
                        if (inUse > 0) engineProblem = Strings.Format("StatusEngineRestoreInUse", inUse);
                        else if (unproven > 0) engineProblem = Strings.Format("StatusEngineRestoreNoSource", unproven);
                    }
                }

                // Base-game files the install removes at every overlay, still here from before that
                // rule: moved to a backup now, whatever else the route decides, since a re-lay only
                // removes them as a side effect and an intact install never would. Not while files
                // are held open or blocked — nothing is touched on those routes.
                if (route is not (RepairRoute.Antivirus or RepairRoute.InUse)
                    && preReport.CountOf(IntegrityKind.Leftover) > 0)
                {
                    var leftovers = preReport.PathsOf(IntegrityKind.Leftover);
                    var cleanupManifest = preManifest!;
                    var cleanupManualRoot = _config.Aoe3ManualPath;
                    var cleaned = await Task.Run(() => RemoveLeftovers(
                        installPath, preProfile, cleanupManifest, leftovers, cleanupManualRoot, preToken));
                    if (cleaned != null)
                    {
                        var gone = cleaned.Where(c => c.Removed).Select(c => c.Path)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                        leftoversRemoved = gone.Count;
                        if (gone.Count > 0)
                        {
                            preReport = preReport with
                            {
                                Findings = preReport.Findings
                                    .Where(f => !(f.Kind == IntegrityKind.Leftover && gone.Contains(f.Path)))
                                    .ToList(),
                            };
                            route = IntegrityService.Route(preReport);
                        }
                        int stuck = cleaned.Count(c => !c.Removed);
                        if (stuck > 0) leftoverProblem = Strings.Format("StatusLeftoverInUse", stuck);
                    }
                    else
                    {
                        // Refused (the log says why): do not stop the repair over files it will not touch.
                        preReport = preReport with
                        {
                            Findings = preReport.Findings.Where(f => f.Kind != IntegrityKind.Leftover).ToList(),
                        };
                        route = IntegrityService.Route(preReport);
                    }
                }

                if (route == RepairRoute.Antivirus)
                {
                    // Re-downloading would be blocked on the same file: the exclusions are the fix.
                    // Raised as the exception the re-lay throws, so ONE handler opens the dialog.
                    throw new Services.PayloadFileBlockedException(preReport.PathsOf(IntegrityKind.Blocked)[0]);
                }
                if (route is RepairRoute.InUse or RepairRoute.EngineOnly or RepairRoute.Cleanup)
                {
                    // Nothing the payload can fix: say what is wrong, download nothing, stamp nothing.
                    var why = route == RepairRoute.EngineOnly && engineProblem != null
                        ? engineProblem
                        : route == RepairRoute.Cleanup && leftoverProblem != null
                            ? leftoverProblem
                            : IntegrityMessage(preReport, preProfile)!;
                    SetStatus(why);
                    ShowProgressError(why);
                    return;
                }

                if (route == RepairRoute.Nothing)
                {
                    // Intact — skip the multi-GB download. Don't return: fall through
                    // so the pending-update continuation below still runs.
                    intact = true;
                    intactFilesChecked = preReport.FilesChecked;
                    SetStatus(Strings.Format("StatusRepairNothing", preReport.FilesChecked));
                }
                else
                {
                    // Damaged — re-lay the WHOLE overlay (not just the damaged set).
                    //
                    // ORDER, and each step is placed where it is for a reason: settle the version
                    // (the X→Y question) and the payload first; stop if we already know we are
                    // offline; then the disk requirement, measured on the real payload; admin LAST,
                    // right before the first write, carrying a ticket so the elevated launcher
                    // resumes this repair; and the game check again, because the verify above can
                    // take minutes. It used to ask for admin and space before knowing any of it, so
                    // an offline or declined repair still cost a UAC prompt.
                    if (!await ResolvePlainRepairTargetAsync()) return;
                    var repairPayload = await EnsurePayloadAsync();
                    if (repairPayload == null) return;
                    if (StopIfKnownOffline()) return;
                    var repairBytes = await MeasurePayloadBytesAsync(repairPayload);
                    // Planned (and logged) only while "Download only what changed" is on; off, the
                    // whole download, with nothing computed.
                    var granular = preManifest != null && GranularRestoreEnabled
                        ? await PlanGranularAsync(repairPayload,
                            preReport.PathsOf(IntegrityKind.Missing, IntegrityKind.Damaged),
                            preManifest, svc.Profile, installPath,
                            preOptions.TranslationActive, repairBytes)
                        : null;
                    bool actGranular = granular != null && GranularRestoreEnabled
                        && Services.Repair.GranularRestore.MayAct(
                            granular.Plan, repairBytes, preReport.CountOf(IntegrityKind.Structural));
                    // A granular restore downloads megabytes, not the mod: no cost question, no
                    // multi-GB space check. If it falls back, both are asked below before the re-lay.
                    if (!actGranular)
                    {
                        if (!ConfirmRepairCost(damaged.Count, repairBytes))
                            throw new OperationCanceledException();
                        if (!ConfirmRepairSpaceOk(installPath, repairBytes))
                            throw new OperationCanceledException();
                    }
                    // Placed here (not for the intact branch above) so an intact repair never
                    // prompts. Returns → the finally resets busy.
                    if (!await EnsureInstallWritableOrElevateAsync(installPath, installPath, svc.Profile,
                            Services.Repair.RepairResume.Build(svc.Profile.Id, update: false)))
                        return;
                    if (!EnsureGameNotRunning()) return;

                    if (actGranular)
                    {
                        SetStatus(Strings.Format("StatusRepairGranularWorking",
                            granular!.Plan.Items.Count, FormatBytes(granular.Plan.EstimatedBytes)));
                        var granularBackup = Path.Combine(AppPaths.DataDir, "granular-backup",
                            Services.OperationJournal.KeyFor(installPath), DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                        var restoreManifestHashes = preManifest!.FileHashes;
                        var restoreToken = _operatingCts!.Token;
                        var restored = await Task.Run(() => Services.Repair.GranularRestore.RestoreAsync(
                            granular.Reader.ReadAsync, installPath, granular.Plan, restoreManifestHashes,
                            granularBackup, BeginJournal, restoreToken));
                        if (restored != null)
                        {
                            granularRestored = restored.Count;
                            granularBytes = granular.Plan.EstimatedBytes;
                            relayOutcome = new NativeInstallService.ReoverlayOutcome(restored, ManifestWritten: true);
                            DiagnosticLog.Write($"Granular restore: {restored.Count} file(s) restored — " +
                                                string.Join(", ", restored.Take(50)));
                        }
                        else
                        {
                            // Nothing was changed: the ordinary repair runs, with its usual questions.
                            if (!ConfirmRepairCost(damaged.Count, repairBytes))
                                throw new OperationCanceledException();
                            if (!ConfirmRepairSpaceOk(installPath, repairBytes))
                                throw new OperationCanceledException();
                        }
                    }

                    // The whole overlay — unless the granular restore above already did the work.
                    if (granularRestored == 0)
                    {
                        SetStatus(Strings.Format("StatusRepairingFiles", damaged.Count));
                        ProgressPanelControl.LblCurrentPatch.Text =
                            Strings.Format("StatusRepairingFiles", damaged.Count);
                        relayOutcome = await RelayWithRetryAsync(async () =>
                        {
                            var p = await EnsurePayloadAsync()
                                    ?? throw new OperationCanceledException("payload could not be resolved");
                            return await nativeInstaller.InstallModOnlyAsync(
                                svc.Profile,
                                LaidVersionFor(p),
                                p.Urls,
                                installPath,
                                dlProgress,
                                statusProgress,
                                phaseProgress,
                                extractProgress,
                                overlayProgress,
                                payloadSha256: p.Sha256,
                                ct: _operatingCts!.Token,
                                beforeFirstWrite: BeginJournal);
                        });
                    }
                }
            }
            else
            {
                // This branch ALWAYS writes (delta patch or full re-overlay) — a
                // GitHubReleases update, a version pick, or a repair of an install
                // with no per-file hashes. Elevate on demand if the folder isn't
                // writable (asInvoker + protected non-Steam folder). Returns → the
                // finally resets busy. The ticket resumes a repair or a plain update after the
                // elevation; a picked version is not re-expressible on a command line, so that one
                // is re-chosen by hand.
                if (StopIfKnownOffline()) return;
                if (!await EnsureInstallWritableOrElevateAsync(installPath, installPath, svc.Profile,
                        targetReleaseTag != null
                            ? null
                            : Services.Repair.RepairResume.Build(svc.Profile.Id, update: asUpdate,
                                ContextTokenOf(installContext))))
                    return;

                // Delta patches first (an update, or a version the user picked, when the mod opted
                // in): apply just the changed files, chaining hops when that is cheaper than the
                // full download. Any doubt leaves deltaApplied false and we fall through to the
                // full re-overlay below — patching can never make an update worse than the full
                // path, only faster. See DeltaChainPlanner and DeltaPatchService.
                bool deltaApplied = false;
                // Hoisted so the fallback below can consult the SAME graph — it already answers
                // "does the target ship a full zip", which decides whether the ordinary full
                // re-overlay is even possible. Re-fetching would cost another rate-limited call.
                IReadOnlyList<DeltaChainPlanner.ReleaseSnapshot> graph =
                    Array.Empty<DeltaChainPlanner.ReleaseSnapshot>();
                var patchTargetTag = "";
                // ResolveDeltaTarget owns the WHICH-OPERATION half of the rule: null for a plain
                // repair, the picked tag for a version change, the effective tag otherwise. It used
                // to read `asUpdate && targetReleaseTag == null`, which locked the version picker
                // out of patches AND — because `graph` below is only filled here — left the
                // patch-only rescue unreachable on that path, so picking a release that ships no
                // full .zip surfaced the raw "No asset matching ''" instead.
                var targetTag = DeltaPatchService.ResolveDeltaTarget(
                    svc.Profile, asUpdate, targetReleaseTag,
                    EffectiveGitHubTag(svc.Profile));
                if (targetTag != null)
                {
                    var gh = svc.Profile.GitHubReleases!;
                    var installedTag = _config.GetState(svc.Profile.Id).LastKnownVersion;
                    patchTargetTag = targetTag;

                    graph = await new GitHubReleaseDownloader()
                        .ListReleaseGraphAsync(gh.SourceRepo, _operatingCts!.Token);

                    // TargetOnly: the only full download the planner may weigh against a patch
                    // route is the target's OWN zip, so the choice is exactly "patch versus the
                    // download we would do anyway" — never a quiet reinstall from an older release.
                    var plan = DeltaChainPlanner.Build(
                        graph, installedTag, targetTag, DeltaChainPlanner.BaselinePolicy.TargetOnly,
                        nonPayloadAsset: svc.Profile.UserDataPayload);

                    // "Download only what changed" off: the whole download — unless the target has
                    // none, in which case patching is the only way there (IncrementalDownloads).
                    var targetRel = graph.FirstOrDefault(r => string.Equals(r.Tag, targetTag, StringComparison.OrdinalIgnoreCase));
                    bool targetFull = targetRel == null
                        || DeltaChainPlanner.HasFullPayload(targetRel, svc.Profile.UserDataPayload);
                    if (!Services.Repair.IncrementalDownloads.MayPatch(_config.DeltaDownloadsOnly, targetFull))
                    {
                        DiagnosticLog.Write("Update: \"Download only what changed\" is off; taking the full download.");
                        plan = null;
                    }

                    if (plan != null && plan.StartsFromInstalled && plan.PatchSteps.Count > 0)
                    {
                        // One space check for the whole plan, not one prompt per hop. Declining
                        // throws, by the convention ConfirmDeltaSpaceOk documents.
                        if (!ConfirmDeltaSpaceOk(installPath, plan.PatchSteps.Max(s => s.Bytes)))
                            throw new OperationCanceledException();

                        BeginJournal();
                        var reached = await ApplyGitHubPatchChainAsync(
                            nativeInstaller, installPath, installedTag, plan.PatchSteps,
                            statusProgress, phaseProgress);
                        deltaApplied = string.Equals(reached, targetTag, StringComparison.OrdinalIgnoreCase);
                        relaidUnknown = true;
                    }
                }

                if (!deltaApplied)
                {
                    // The full re-overlay re-downloads a payload; each branch below warns on low
                    // space once it knows WHICH payload, and so how big.

                    // Can the ordinary full path even run? It downloads the TARGET release's own
                    // zip, and a mod that ships patch-only releases has none there. Answer it from
                    // the graph we already hold — no extra rate-limited call, and no error status
                    // from a lookup we expect to fail.
                    bool targetHasFullZip = true;
                    if (graph.Count > 0 && !string.IsNullOrEmpty(patchTargetTag))
                    {
                        var targetRelease = graph.FirstOrDefault(r =>
                            string.Equals(r.Tag, patchTargetTag, StringComparison.OrdinalIgnoreCase));
                        targetHasFullZip = targetRelease != null
                            && GitHubReleaseDownloader.PickAssetIndex(
                                   targetRelease.Assets.Select(a => a.Name).ToList(), null,
                                   svc.Profile.UserDataPayload) != null;
                    }

                    if (!targetHasFullZip)
                    {
                        // RESCUE: reinstall from the newest baseline and patch up from there —
                        // exactly what a fresh install does. Reaches the players the chain cannot:
                        // a DETECTED install whose version the launcher never knew (which it
                        // deliberately offers to update, precisely to self-heal that state), one
                        // further behind than the hop cap, or one whose tag has fallen off the
                        // release listing.
                        //
                        // installedTag: null is deliberate. It forces a route that STARTS at a
                        // baseline; passing the real tag would let the planner re-propose the very
                        // hops that just failed, and we would retry them.
                        var rescue = DeltaChainPlanner.Build(
                            graph, installedTag: null, patchTargetTag,
                            DeltaChainPlanner.BaselinePolicy.Any,
                            nonPayloadAsset: svc.Profile.UserDataPayload);
                        var baseStep = rescue?.Steps.FirstOrDefault();

                        if (baseStep == null || baseStep.Kind != DeltaChainPlanner.StepKind.FullBaseline)
                        {
                            // No baseline anywhere: the MOD has no complete version published, and
                            // nothing the player can do fixes it. Say so, rather than leaking
                            // "No asset matching '' (or *.zip fallback)" which reads as a launcher
                            // fault and arrives as a bug report.
                            DiagnosticLog.Write(
                                $"No full .zip on '{patchTargetTag}' and no reachable baseline for " +
                                $"{svc.Profile.Id} — cannot update.");
                            SetStatus(Strings.Get("StatusNoBaselineRelease"));
                            return;
                        }

                        DiagnosticLog.Write(
                            $"Rescue: '{patchTargetTag}' ships no full .zip; reinstalling from baseline " +
                            $"'{baseStep.ToTag}' + {rescue!.PatchSteps.Count} patch(es).");

                        // The manifest must name the bytes actually laid down — the baseline's tag,
                        // not the target's — or the chain that follows pre-verifies against a
                        // version this install never had.
                        if (!ConfirmRepairSpaceOk(installPath, baseStep.Bytes))
                            throw new OperationCanceledException();
                        relaidUnknown = true;
                        relayOutcome = await nativeInstaller.InstallModOnlyAsync(
                            svc.Profile,
                            baseStep.ToTag,
                            DeltaChainPlanner.BaselineUrlsOf(baseStep).ToArray(),
                            installPath,
                            dlProgress,
                            statusProgress,
                            phaseProgress,
                            extractProgress,
                            overlayProgress,
                            payloadSha256: null,
                            ct: _operatingCts!.Token,
                            beforeFirstWrite: BeginJournal);

                        var rescueState = _config.GetState(svc.Profile.Id);
                        rescueState.LastKnownVersion = baseStep.ToTag;
                        _config.Save();
                        actuallyLaidDown = baseStep.ToTag;

                        if (rescue.PatchSteps.Count > 0)
                            actuallyLaidDown = await ApplyGitHubPatchChainAsync(
                                nativeInstaller, installPath, baseStep.ToTag, rescue.PatchSteps,
                                statusProgress, phaseProgress);
                    }
                    else
                    {
                        if (plainRepair && !await ResolvePlainRepairTargetAsync()) return;
                        var fullPayload = await EnsurePayloadAsync();
                        if (fullPayload == null) return;
                        if (!ConfirmRepairSpaceOk(installPath, await MeasurePayloadBytesAsync(fullPayload)))
                            throw new OperationCanceledException();
                        // Mod-only install on top of existing (overwrites all overlay files).
                        // Repair re-stamps the manifest with the version we just verified.
                        relayOutcome = await RelayWithRetryAsync(async () =>
                        {
                            var p = await EnsurePayloadAsync()
                                    ?? throw new OperationCanceledException("payload could not be resolved");
                            return await nativeInstaller.InstallModOnlyAsync(
                                svc.Profile,
                                LaidVersionFor(p),
                                p.Urls,
                                installPath,
                                dlProgress,
                                statusProgress,
                                phaseProgress,
                                extractProgress,
                                overlayProgress,
                                payloadSha256: p.Sha256,
                                ct: _operatingCts!.Token,
                                beforeFirstWrite: BeginJournal);
                        });
                    }
                }
            }

            // A full re-lay of a payload that knows its version laid exactly that version; the tail
            // stamps it instead of guessing. The baseline rescue sets this itself and never reaches
            // here with a versioned payload (GitHubReleases resolutions carry none).
            if (relayOutcome != null && granularRestored == 0 && string.IsNullOrEmpty(actuallyLaidDown)
                && !string.IsNullOrEmpty(payload?.Version))
            {
                actuallyLaidDown = payload!.Version;
                DiagnosticLog.Write($"Repair laid payload version '{actuallyLaidDown}'.");
            }

            var recheckProfile = svc.Profile;
            if (testManifest != null)
            {
                var manualAoe3 = _config.Aoe3ManualPath;
                var copies = _config.GetAllInstallPaths();
                // No cancelling here: it is short, and what is left half done has no second chance, because
                // the record of the test version is already gone from the disk.
                baseFilesLeft = await Task.Run(() => RestoreBaseFiles(installPath, recheckProfile, testManifest, manualAoe3, copies));
            }
            IntegrityReport recheck;
            if (intact)
            {
                // Nothing was re-laid; the verify we just ran is the proof it's good.
                recheck = new IntegrityReport(Array.Empty<IntegrityFinding>(), true, intactFilesChecked);
            }
            else
            {
                // Re-verify. Show it's still working (don't flash 100% as "done").
                SetStatus(Strings.Get("StatusVerifying"));
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("StatusVerifying");
                // Every recorded file gets existence + size (a FileInfo, no read) and only what was
                // damaged before, plus the probe and key files, is hashed again. A full re-hash would
                // re-read the multi-GB overlay we just wrote to prove nothing, and looked frozen;
                // the old structural-only check proved too little to print "re-verified".
                var recheckOptions = DiagnoseOptionsFor(recheckProfile) with
                {
                    HashOnly = IntegrityService.RecheckHashSet(preReport, recheckProfile),
                };
                var recheckToken = _operatingCts!.Token;
                recheck = await Task.Run(() => IntegrityService.Diagnose(
                    installPath, recheckProfile, recheckOptions, null, recheckToken));
                if (!recheck.IsHealthy)
                    foreach (var f in recheck.Findings.Take(100))
                        DiagnosticLog.Write($"  recheck {IntegrityService.FormatLine(f)}");
            }
            // Engine damage is not something a re-lay can change, so it never blocks recording what
            // WAS laid — an update must still stamp its version — but it is reported below.
            int engineRemaining = recheck.CountOf(IntegrityKind.Engine);
            int overlayRemaining = recheck.Findings.Count - engineRemaining;

            ProgressPanelControl.PatchProgress.Value = 100;
            ProgressPanelControl.OverallProgress.Value = 100;

            // A plain repair that re-laid the overlay wrote canonical English over the translated
            // files (and refreshed the snapshot from those canonical bytes). Put the player's
            // language back: same install, same version, so no compatibility decision is due —
            // that is ReconcileAfterUpdate's job for UPDATES, which keeps its own call below.
            // It used to run only for updates, so a repair silently dropped the translation
            // while the UI still showed it as active. BEFORE the addons, so a later snapshot
            // refresh can never read an addon's bytes as the canonical ones.
            if (plainRepair && !intact)
                ReapplyActiveTranslationAfterRepair(installPath, recheckProfile);

            // Put the user's addons back before reporting success — but ONLY where this run
            // re-laid their files. An intact repair re-laid nothing: re-applying there discarded
            // every addon backup and backed up the addon's OWN bytes as the "original", so the
            // mod's real files were lost for good and disabling the addon changed nothing.
            if (!intact)
                await ReapplyAddonsAfterOverlayAsync(
                    installPath, recheckProfile, relaidUnknown ? null : relayOutcome?.Relaid);

            // Same placement rationale as the addons above: this one line is downstream of the
            // delta chain, the baseline rescue and the plain full re-overlay, so every path that
            // re-lays this mod re-checks its My Games seed.
            await ApplyUserDataPayloadAsync(
                installPath, recheckProfile,
                string.IsNullOrEmpty(actuallyLaidDown)
                    ? ResolveInstallVersion(svc, overrideTag: targetReleaseTag ?? repairTag)
                    : actuallyLaidDown!);

            // Shortcuts an older build wrote as NTFS STREAMS (a display name with a colon) are
            // replaced here on every route that COMPLETES (intact, granular, re-lay, delta) — an
            // intact repair or a granular restore lays no overlay, so the re-overlay's own cleanup
            // never runs for them, and an intact install whose manifest records one is exactly the
            // case this exists for. A repair that stops early (in use, antivirus, offline…) leaves
            // them for the next one. Off the UI thread: it reads the manifest, which for WoL is
            // tens of MB.
            await Task.Run(() => NativeInstallService.HealLegacyShortcuts(recheckProfile, installPath));

            // The files are on disk but the record of them is not: say so rather than "repaired".
            // Nothing is stamped, so the next check re-reads the real state.
            bool manifestLost = relayOutcome != null && !relayOutcome.ManifestWritten;

            if (manifestLost)
            {
                var lostMsg = Strings.Get("StatusRepairManifestNotSaved");
                SetStatus(lostMsg);
                ShowProgressError(lostMsg);
            }
            else if (overlayRemaining == 0)
            {
                // Persist the version we just laid down. For GitHubReleases this
                // is the effective tag (approved, or the resolved latest for
                // follow-latest mods), so the next CheckAsync sees installed ==
                // latest and stops offering the update (hides the Update button).
                //
                // EXCEPT after a baseline rescue, which reinstalls from a baseline and patches up
                // and may stop short of the target. Stamping the target there would claim a
                // version the install does not have — the exact incoherence the per-hop commit
                // exists to prevent — and every later pre-verify would then refuse.
                var st = _config.GetState(svc.Profile.Id);
                // Only what was ACTUALLY laid may be recorded (RepairPolicy.StampAfterRepair).
                // An intact repair wrote nothing: it used to stamp the effective tag anyway, which
                // hid the Update button for a player who was behind and rang a false "updated".
                // A granular restore put back the RECORDED bytes of a few files: the version on disk
                // is the one the manifest already names, exactly as for an intact repair.
                string? laid = intact || granularRestored > 0
                    ? null
                    : string.IsNullOrEmpty(actuallyLaidDown)
                        ? ResolveInstallVersion(svc, overrideTag: targetReleaseTag ?? repairTag)
                        : actuallyLaidDown;
                string? ownManifestVersion =
                    preManifest != null && InstallIdentity.BelongsTo(preManifest, svc.Profile)
                        ? preManifest.Version
                        : null;
                var stamp = Services.Repair.RepairPolicy.StampAfterRepair(
                    svc.Profile.UpdateMechanism, laid, ownManifestVersion,
                    svc.CurrentVersion?.Ver);
                var laidDownVersion = stamp ?? "";
                if (stamp != null)
                {
                    // An intact repair only corrects the LABEL to what is already on disk; moving
                    // the notified marker with it keeps the reconcile backstop from reading that
                    // correction as a finished update.
                    if (intact && !string.Equals(st.LastKnownVersion, stamp, StringComparison.OrdinalIgnoreCase))
                        st.NotifiedInstalledVersion = stamp;
                    st.LastKnownVersion = stamp;
                }

                // Version switch (Fase 1): if the user installed a version OTHER
                // than the recommended one, PIN it so the launcher doesn't
                // immediately offer to "update" them back (the same pause
                // mechanism as Fase 0). Installing the recommended version clears
                // any stale pin so updates flow normally again. Baseline =
                // EffectiveGitHubTag, not the raw approved tag: for a
                // follow-latest mod, picking the latest in the picker is
                // "following the recommendation", not a deviation to pin (a pin
                // there would suppress every future follow-latest update);
                // without followLatest, effective == approved — zero change.
                if (targetReleaseTag != null)
                {
                    // The one the test channel offers is no deviation either: a pin there is what
                    // left a tester without the next one.
                    var baseline = EffectiveGitHubTag(svc.Profile);
                    st.PinnedVersion =
                        string.Equals(laidDownVersion, baseline, StringComparison.OrdinalIgnoreCase)
                            ? ""
                            : laidDownVersion;
                }
                _config.Save();
                updated = true;
                // The manifest is saved and the recheck passed: the install is coherent again.
                Services.OperationJournal.Clear(installPath);

                // Leave a bell entry for what the user just did.
                //
                // This is the ONLY direct raise on the GitHubReleases path: install,
                // update, version-pick and repair all funnel through here, while the
                // raises in InstallAsync / ApplyAsync cover the full-install and
                // WolPatcher paths. Without it this path relied entirely on
                // ReconcileUpdateFinishedNotification, which only reacts to a version
                // ADVANCE — so a downgrade through the version picker, a repair, or a
                // re-install of the same version were all silent. A maintainer hit
                // exactly that: downgraded, updated back, and got nothing.
                //
                // ORDER IS LOAD-BEARING: this runs BEFORE the post-operation CheckAsync
                // (fired after the finally, via `else if (updated)`), so the backstop
                // finds this item and dedups itself out. Raise it after the re-check and
                // the two would both fire, because the raise below bypasses dedup.
                RaiseRepairFinishedBell(asUpdate, targetReleaseTag, laidDownVersion, intact, installContext);

                // Intact (nothing was re-laid) → "nothing to repair"; otherwise the
                // usual update/repair-success line.
                var okMsg = intact
                    ? (engineRestored, leftoversRemoved) switch
                    {
                        ( > 0, > 0) => Strings.Format("StatusRepairFixedLocally", engineRestored, leftoversRemoved),
                        ( > 0, _) => Strings.Format("StatusRepairEngineRestored", engineRestored),
                        (_, > 0) => Strings.Format("StatusRepairLeftoversRemoved", leftoversRemoved),
                        _ => Strings.Format("StatusRepairNothing", intactFilesChecked),
                    }
                    : granularRestored > 0
                        ? Strings.Format("StatusRepairGranular", granularRestored, FormatBytes(granularBytes))
                        : Strings.Get(asUpdate ? "StatusUpdateSuccess" : "StatusRepairSuccess");
                if (engineRemaining > 0)
                {
                    // The mod's files are right, the base engine still is not: say so instead of
                    // "repaired" — this is the case that used to read as fixed.
                    var engineMsg = engineProblem ?? IntegrityMessage(recheck, recheckProfile)!;
                    SetStatus(engineMsg);
                    ShowProgressError(engineMsg);
                }
                else
                {
                    if (baseFilesLeft > 0) okMsg = Strings.Format("StatusBaseFilesLeft", baseFilesLeft);
                    SetStatus(okMsg);
                    repairResult = okMsg;
                    // Repair: the user could already play before; no need to
                    // surface PLAY on completion (sidebar already has PLAY).
                    ShowProgressCompleted("ProgressTitleCompleted", okMsg);
                }
                // Free the re-downloaded payload from %Temp% (see InstallAsync).
                _ = System.Threading.Tasks.Task.Run(NativeInstallService.TryCleanupTemp);
            }
            else
            {
                var msg = IntegrityService.Route(recheck) is RepairRoute.InUse or RepairRoute.Antivirus
                    ? IntegrityMessage(recheck, recheckProfile)!
                    : Strings.Format("StatusRepairPartial", overlayRemaining);
                SetStatus(msg);
                ShowProgressError(msg);
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus(Strings.Get("StatusCancelledUpdate"));
            ShowProgressCancelled();
        }
        catch (Services.PayloadFileBlockedException ex)
        {
            // An antivirus quarantined a mod file while it was re-laid. Retrying re-downloads the
            // whole payload only to be blocked again, so no Retry: the dialog (after the finally,
            // so the busy state is already cleared) names the folders to exclude, exactly as the
            // install path does.
            DiagnosticLog.Write($"Repair aborted — antivirus blocked payload file: {ex}");
            var avMsg = Strings.Format("InstallDefenderBlocked", ex.BlockedFile);
            SetStatus(avMsg);
            ShowProgressError(avMsg);
            antivirusBlockedFile = ex.BlockedFile;
        }
        catch (Services.SetupPathKeyAccessException ex)
        {
            // Named before the generic handler: the raw .NET text ("Requested registry access
            // is not allowed") gives no hint that the answer is to run as administrator.
            DiagnosticLog.Write($"Repair failed — the private registry key needs admin: {ex}");
            SetStatus(Strings.Get("StatusPrivateKeyNeedsAdmin"));
            ShowProgressError(Strings.Get("StatusPrivateKeyNeedsAdmin"));
        }
        catch (Services.SetupPathPatchException ex)
        {
            DiagnosticLog.Write($"Repair failed — cannot patch the setup path: {ex}");
            var patchMsg = Strings.Format("StatusInstallSetupPathFailed", Path.GetFileName(ex.ExePath));
            SetStatus(patchMsg);
            ShowProgressError(patchMsg);
        }
        catch (Exception ex)
        {
            SetStatus($"Error: {ex.Message}");
            DiagnosticLog.Write($"Repair failed: {ex}");
            ShowProgressError(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_activeNativeInstaller, nativeInstaller)) _activeNativeInstaller = null;
            SetBusy(false);
            ShowDownloadControls(false);
            ResetProgressUI();
        }

        if (antivirusBlockedFile != null)
        {
            AntivirusExclusionDialog.ShowBlocked(this, antivirusBlockedFile, installPath);
            return;
        }

        // After a successful GitHubReleases update, re-check so the StatusCard /
        // Update button reflect that installed == approved now (button hides).
        if (asUpdate && updated)
        {
            // The GH re-overlay path doesn't run the WolPatcher post-update
            // translation reconcile, so do it here: revert an incompatible pack
            // to English and notify. Safe no-op when no pack is active.
            try
            {
                var profile = svc.Profile;
                var ts = TranslationService.ForProfile(svc.InstallPath!, profile);
                // Reconcile translations against the version we actually installed: the chosen tag, or the
                // one this copy follows now. Never LatestVersion, which is of the last CHECK: turning the
                // test versions on or off and installing at once leaves it at the other channel's.
                var installedVer = ResolveInstallVersion(svc, overrideTag: targetReleaseTag);
                var notice = ts.ReconcileAfterUpdate(
                    _config, profile.Id,
                    string.IsNullOrWhiteSpace(installedVer) ? svc.LatestVersion?.Ver ?? "" : installedVer);
                ShowTranslationRevertNotice(notice);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"GH post-update translation reconcile failed: {ex.Message}");
            }
            if (displayed)
            {
                InvalidateActiveModCheckCache();
                await CheckAsync();
                RestateRepairResult();
            }
            else
            {
                ForgetCheckResult(svc.Profile.Id);
            }
        }
        // A plain Repair (asUpdate == false) must also refresh the UI so the
        // CTA reflects the now-recognized install — the asUpdate branch above
        // already did this for updates. With manifest-baseline recognition a
        // successful repair flips CurrentVersion from null to a real value, so
        // the primary action moves off the stale "Install".
        else if (updated && !displayed)
        {
            ForgetCheckResult(svc.Profile.Id);
        }
        else if (updated)
        {
            InvalidateActiveModCheckCache();
            await CheckAsync();
            RestateRepairResult();

            // Auto-continue: a WolPatcher repair re-lays the base payload, which
            // can leave the install behind the latest version (the base is a
            // snapshot + incremental patches). Rather than make the user notice
            // "Update available" and click it, chain straight into the update
            // flow — the same entry point the Update button uses for pending
            // patches. No loop risk: applying the patches reaches the latest
            // version and clears _pendingDownloads; GitHubReleases repairs lay
            // the full version so they have none.
            //
            // Never past a pin: ApplyCheckResult keeps the pending list while it pauses the prompt,
            // so without this a repair would apply exactly the patches the player chose not to take.
            if (_pendingDownloads.Count > 0 && !_isBusy)
            {
                if (ActiveModPausedByPin())
                {
                    DiagnosticLog.Write("Repair: pending patches not applied — the installed version is pinned.");
                    return;
                }
                if (!EnsureGameNotRunning()) return;
                SetStatus(Strings.Get("StatusContinuingUpdate"));
                await ApplyUpdateWithElevationCheckAsync();
            }
        }

        // The re-check has just written "Up to date" over what the repair did. Put the result
        // back unless the re-check found something the player has to act on.
        void RestateRepairResult()
        {
            if (Services.Repair.RepairPolicy.KeepResultAfterRecheck(
                    repairResult, _pendingDownloads.Count, _primaryAction == PrimaryAction.Update))
                SetStatus(repairResult!);
        }
    }

    /// <summary>
    /// Surfaces a post-update translation revert to the user (instead of the old
    /// silent fall-back to English). No-op when <paramref name="notice"/> is null.
    /// </summary>
    private void ShowTranslationRevertNotice(Models.TranslationRevertNotice? notice)
    {
        if (notice == null) return;
        var forVer = notice.PackForVersions.Count > 0
            ? string.Join(", ", notice.PackForVersions)
            : "?";
        var body = Strings.Format(
            "TranslationRevertedBody", notice.PackName, forVer, notice.NewModVersion ?? "?");
        SetStatus(body);
        ThemedConfirmDialog.Notice(this,
            Strings.Get("TranslationRevertedTitle"),
            body,
            ConfirmTone.Info);
    }

    /// <summary>
    /// Ensure a FOLDER is writable, restarting the launcher elevated when it isn't. Returns true
    /// when the caller may proceed; false when it must bail — the launcher is restarting elevated
    /// (this process is shutting down) or the player declined.
    ///
    /// <para>Folder only: for a write that may also need a mod's private registry key, use
    /// <see cref="EnsureInstallWritableOrElevateAsync"/>, which asks Windows for that key alone
    /// instead of restarting. This one stays for the translation apply, which has no mod key to
    /// create.</para>
    /// </summary>
    private bool EnsureInstallWritableOrElevate(string installPath)
    {
        if (ElevationService.CanWriteTo(installPath)) return true;
        DiagnosticLog.Write($"Cannot write to '{installPath}'. Prompting to relaunch elevated.");
        return RelaunchElevatedForFolder(installPath, _updateService.Profile, resumeArguments: null);
    }

    /// <summary>
    /// Ensure an install / repair / update may write, asking for administrator rights in the
    /// cheapest form that works (<see cref="ElevationService.Decide"/>). Returns true when the
    /// caller may proceed.
    ///
    /// <para><b>Two different reasons need admin, and they used to share one prompt that named
    /// neither.</b> A folder this account cannot write (Program Files) needs the whole launcher
    /// to restart elevated. A <see cref="ModProfile.PrivateSetupPath"/> mod in a WRITABLE folder —
    /// a Steam library usually is — needs only its own HKLM key, so Windows is asked for that one
    /// write (<see cref="PrivateKeyHelper"/>) and the launcher carries on unelevated, with the
    /// player's choices intact. The old prompt said "Wars of Liberty is installed in a protected
    /// folder… to apply updates" for every mod and every reason, which is how an Age of Dynasties
    /// install read as if choosing to copy settings from Wars of Liberty had asked for admin.</para>
    ///
    /// <para><paramref name="writeProbe"/> is the folder whose writability is tested (the parent
    /// when the install folder does not exist yet); <paramref name="installFolder"/> is what the
    /// key will point at. Both facts are logged separately: the old line claimed an HKLM key was
    /// needed even when the folder was the problem.</para>
    /// </summary>
    private async Task<bool> EnsureInstallWritableOrElevateAsync(
        string writeProbe, string installFolder, ModProfile? profile, string? resumeArguments)
    {
        var folderWritable = ElevationService.CanWriteTo(writeProbe);
        var keyToWrite = PlanPrivateKeyWrite(profile, installFolder);
        var helperArguments = keyToWrite == null ? null : PrivateKeyHelper.BuildArguments(keyToWrite, installFolder);
        var route = ElevationService.Decide(folderWritable, keyToWrite != null, helperArguments != null);
        if (route == ElevationService.ElevationRoute.Proceed) return true;

        DiagnosticLog.Write(
            $"Elevation for '{profile?.Id ?? "?"}' at '{installFolder}': folderWritable={folderWritable}, " +
            $"privateKeyCurrent={keyToWrite == null}{(keyToWrite != null ? $" ({keyToWrite})" : "")} → {route}.");

        if (route == ElevationService.ElevationRoute.WritePrivateKey)
            return await WritePrivateKeyElevatedAsync(profile!, keyToWrite!, installFolder, helperArguments!);

        return RelaunchElevatedForFolder(writeProbe, profile, resumeArguments,
            keyOnly: folderWritable && keyToWrite != null);
    }

    /// <summary>
    /// Restart the whole launcher as administrator, after saying why. Always returns false: either
    /// the launcher is restarting (this process is shutting down) or the player said no.
    /// </summary>
    /// <param name="keyOnly">
    /// The folder is writable and the restart is only for the mod's registry key — the rare case
    /// where its name cannot be handed to <see cref="PrivateKeyHelper"/>. Worded as what it is,
    /// never as a protected folder.
    /// </param>
    private bool RelaunchElevatedForFolder(
        string folder, ModProfile? profile, string? resumeArguments, bool keyOnly = false, Window? owner = null)
    {
        var modName = profile?.DisplayName ?? _updateService.Profile.DisplayName;
        var after = Strings.Get(resumeArguments != null ? "DlgElevationContinues" : "DlgElevationRestartAction");
        var body = keyOnly
            ? Strings.Format("DlgPrivateKeyRestartBody", modName, after)
            : Strings.Format("DlgElevationFolderBody", modName, folder, after);

        var proceed = ThemedConfirmDialog.Ask(
            owner ?? this,
            Strings.Get("DlgElevationRequiredTitle"),
            body,
            Strings.Get("DlgElevationRestartConfirm"),
            Strings.Get("BtnCancel"));
        if (!proceed)
        {
            SetStatus(Strings.Get("StatusElevationDenied"));
            return false;
        }

        if (ElevationService.RelaunchElevated(resumeArguments))
        {
            // Real exit — bypass the close-to-tray interception.
            HardExitRequested = true;
            Application.Current.Shutdown();
        }
        else
        {
            SetStatus(Strings.Get("StatusElevationDenied"));
        }
        return false;
    }

    /// <summary>
    /// Create a <see cref="ModProfile.PrivateSetupPath"/> mod's registry key by asking Windows for
    /// that single write, without restarting the launcher. Returns true once the key is there.
    ///
    /// <para><b>The key is re-read afterwards whatever the helper reported</b>: the registry is the
    /// truth, and an exit code from an elevated process is only a hint about why it failed. The
    /// install then finds the key current at its end and writes nothing more to HKLM
    /// (<see cref="SetupPathPatcher.EnsurePrivateKey"/> returns early); the per-user EULA marker
    /// is still carried over there, by this unelevated process, as it must be.</para>
    /// </summary>
    private async Task<bool> WritePrivateKeyElevatedAsync(
        ModProfile profile, string key, string installFolder, string helperArguments)
    {
        // Without the base game's own key there is nothing to clone — asking for administrator
        // rights first would be a consent prompt for a write that is bound to fail.
        if (!SetupPathPatcher.BaseGameKeyExists())
        {
            var missing = Strings.Format("StatusPrivateKeyBaseMissing", profile.DisplayName);
            DiagnosticLog.Write($"Private key for '{profile.Id}': the base game's key is missing — not prompting.");
            SetStatus(missing);
            ShowProgressError(missing);
            return false;
        }

        var proceed = ThemedConfirmDialog.Ask(
            this,
            Strings.Get("DlgPrivateKeyTitle"),
            Strings.Format("DlgPrivateKeyBody", profile.DisplayName),
            Strings.Get("DlgPrivateKeyConfirm"),
            Strings.Get("BtnCancel"));
        if (!proceed)
        {
            SetStatus(Strings.Get("StatusElevationDenied"));
            return false;
        }

        SetStatus(Strings.Format("StatusPrivateKeyCreating", profile.DisplayName));
        var run = await ElevationService.RunSelfElevatedAsync(helperArguments, TimeSpan.FromMinutes(5));
        var current = SetupPathPatcher.IsPrivateKeyCurrent(key, installFolder);
        DiagnosticLog.Write(
            $"Private key helper for '{profile.Id}': {run.Status}" +
            (run.Status == ElevationService.ElevatedRunStatus.Exited ? $" (exit {run.ExitCode})" : "") +
            (run.Error != null ? $" — {run.Error}" : "") +
            $"; HKLM(32-bit)\\{key} is {(current ? "current" : "NOT current")}.");
        if (current)
        {
            ClearStatus();
            return true;
        }

        if (run.Status == ElevationService.ElevatedRunStatus.Declined)
        {
            SetStatus(Strings.Get("StatusElevationDenied"));
            return false;
        }

        var message = run.Status == ElevationService.ElevatedRunStatus.Exited
                      && run.ExitCode == (int)PrivateKeyHelper.Exit.BaseKeyMissing
            ? Strings.Format("StatusPrivateKeyBaseMissing", profile.DisplayName)
            : Strings.Format("StatusPrivateKeyHelperFailed", profile.DisplayName,
                run.Status == ElevationService.ElevatedRunStatus.Exited
                    ? run.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : run.Status.ToString());
        SetStatus(message);
        ShowProgressError(message);
        return false;
    }

    /// <summary>
    /// True (and says so) when the launcher already knows it is offline, before an operation that
    /// must download asks for admin rights or disk space it could never use. Observed state only
    /// (<see cref="ConnectivityState"/>): an unknown connection proceeds and fails, as before.
    /// </summary>
    private bool StopIfKnownOffline()
    {
        if (!ConnectivityState.IsOffline) return false;
        var msg = Strings.Get("StatusRepairOffline");
        DiagnosticLog.Write("Repair/update stopped before downloading: the launcher is offline.");
        SetStatus(msg);
        ShowProgressError(msg);
        return true;
    }

    /// <summary>
    /// The elevated launcher's half of <see cref="Services.Repair.RepairResume"/>: continue the
    /// repair (or GitHubReleases update) the unelevated one stopped at the admin prompt. Only for
    /// the mod the ticket names and only when it is the active, installed one — a ticket is a
    /// request to continue, never a way to start an operation on something else.
    /// </summary>
    private async Task ResumeRepairAfterElevationAsync(Services.Repair.RepairResume.Ticket ticket,
        InstallCompletion installContext = InstallCompletion.None)
    {
        if (!string.Equals(ticket.ModId, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            DiagnosticLog.Write(
                $"{Services.Repair.RepairResume.Arg} for '{ticket.ModId}' ignored: the active mod is " +
                $"'{_updateService.Profile.Id}'.");
            return;
        }
        if (!_modIsInstalled || _isBusy)
        {
            DiagnosticLog.Write(
                $"{Services.Repair.RepairResume.Arg} for '{ticket.ModId}' ignored: " +
                (_isBusy ? "another operation is running." : "the mod is not installed here."));
            return;
        }
        DiagnosticLog.Write($"Resuming the {(ticket.Update ? "update" : "repair")} of '{ticket.ModId}' after elevation.");
        if (!EnsureGameNotRunning()) return;
        await RepairInstallAsync(asUpdate: ticket.Update, installContext: installContext);
    }

    /// <summary>
    /// The private AoE3 registry key this mod still needs written for this folder, or <b>null</b>
    /// when nothing needs writing (not a <see cref="ModProfile.PrivateSetupPath"/> mod, already
    /// running as administrator, or the key already exists and points here).
    ///
    /// <para>Null once the key is current is the whole reason this is a separate check rather than
    /// a plain "is it a privateSetupPath mod": the key is written ONCE, so the player is asked for
    /// admin when installing and never again on a Repair or an Update. A mod name the patcher
    /// would reject also returns null — the install fails later with a message that actually
    /// explains the problem, and demanding admin first would only add a pointless prompt to a
    /// doomed run.</para>
    ///
    /// <para>Returns the KEY, not a bool, because <see cref="PrivateKeyHelper"/> writes exactly
    /// this key ahead of the install — so it must be the same one the install picks at its end
    /// (<see cref="SetupPathPatcher.PlanKeyForInstall"/> with the same previous key).</para>
    /// </summary>
    private static string? PlanPrivateKeyWrite(ModProfile? profile, string installPath)
    {
        if (profile is not { PrivateSetupPath: true }) return null;
        if (ElevationService.IsRunningAsAdmin()) return null;

        try
        {
            // The SAME key the install will use (SetupPathPatcher.PlanKeyForInstall), or this would
            // skip the prompt for a copy that needs a key of its own and fail at the HKLM write.
            var exeName = string.IsNullOrWhiteSpace(profile.GameExecutable) ? "age3y.exe" : profile.GameExecutable;
            var previous = InstallManifest.TryLoad(installPath);
            var plan = SetupPathPatcher.PlanKeyForInstall(
                SetupPathPatcher.KeyNameFor(profile), installPath, Path.Combine(installPath, exeName),
                previous != null && InstallIdentity.BelongsTo(previous, profile) ? previous.PrivateSetupPathKey : null);
            return SetupPathPatcher.IsPrivateKeyCurrent(plan.Key, installPath) ? null : plan.Key;
        }
        catch (SetupPathPatchException ex)
        {
            // Every key for this mod is taken by another install: the install itself reports that.
            DiagnosticLog.Write($"PlanPrivateKeyWrite: {ex.Message}");
            return null;
        }
        catch (ArgumentException ex)
        {
            // The install path refuses this name before downloading anything, so reaching here
            // means a Repair/Update of a mod whose catalogue name became unusable. Don't demand
            // admin for a run that is going to fail anyway — but say so, because silence here is
            // what let a bad name sail through the gate and die at the end of the install.
            DiagnosticLog.Write($"PlanPrivateKeyWrite: '{profile.DisplayName}' is unusable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Runs the update flow, but first checks whether the launcher has write
    /// permission on the mod's install folder. If it doesn't (typical for
    /// installs under C:\Program Files), prompts the user to consent to a
    /// UAC elevation and relaunches the app with admin privileges.
    /// </summary>
    private async Task ApplyUpdateWithElevationCheckAsync(
        InstallCompletion installContext = InstallCompletion.None)
    {
        if (Services.HarnessMode.Block($"apply update {_updateService.Profile.Id}")) return;
        if (string.IsNullOrEmpty(_updateService.InstallPath))
        {
            await ApplyAsync(installContext);
            return;
        }

        // If we already have write access, just proceed normally
        if (ElevationService.CanWriteTo(_updateService.InstallPath))
        {
            await ApplyAsync(installContext);
            return;
        }

        // We don't have permission. Ask the user to elevate; --update-now makes the elevated
        // instance start the update flow by itself instead of waiting for another click.
        DiagnosticLog.Write(
            $"Cannot write to install folder '{_updateService.InstallPath}'. " +
            "Prompting user to relaunch elevated.");
        RelaunchElevatedForFolder(_updateService.InstallPath, _updateService.Profile,
            Services.UpdateNowArg.For(ContextTokenOf(installContext)));
    }

    // The launcher update found at startup, stashed so the title-bar pill's
    // click handler can open the download dialog without re-checking. Null when
    // no update is available.
    private LauncherUpdateService.UpdateCheckResult? _pendingLauncherUpdate;
    private bool _previewPendingUpdate;

    /// <summary>
    /// Runs the self-update check and swallows any failure — it must never take the
    /// startup path down with it.
    ///
    /// <para><b>The await is the point.</b> This used to <c>return</c> the inner task
    /// instead of awaiting it, and an <c>async Task</c> method hands back its task
    /// immediately: a failure inside it is captured IN the task, so the catch below could
    /// only ever fire for a synchronous throw before the first await — which is to say,
    /// never. The check would fail and log nothing, leaving no way to tell a working
    /// check from a dead one.</para>
    /// </summary>
    /// <param name="force">
    /// Ignore the cached ETag and open the update dialog straight away if one is pending.
    ///
    /// <para>For the one case where waiting is not an option: the backend just refused this
    /// build from multiplayer. A conditional check used to answer 304 — "nothing changed" —
    /// which read as no update and left the player told to update with nothing offering to do
    /// it. (Since the ETag is only sent for a release that is not newer than this binary, a 304
    /// is the truth now; skipping it stays as a backstop, at one request on a path that runs
    /// once.) And the pill alone is not enough there, because the player is looking at a
    /// refusal dialog, not at the title bar.</para>
    /// </param>
    private async Task CheckForLauncherUpdateAsync(bool force = false)
    {
        // Set BEFORE the first await: a check that reaches the server reports success, which can
        // flip connectivity back online while this is still running, and the online edge must not
        // start a second check on top of it.
        _launcherCheckInFlight = true;
        try
        {
            await CheckForLauncherUpdateInnerAsync(force);
        }
        catch (Exception ex)
        {
            _lastLauncherCheckFailed = true;
            DiagnosticLog.Write($"Launcher self-update error: {ex.Message}");
        }
        finally
        {
            _launcherCheckInFlight = false;
        }
    }

    /// <summary>
    /// The last self-update check got NO answer (offline, timed out, an HTTP error) — as distinct
    /// from answering "nothing newer". Read by the online edge, which asks again, and by the
    /// Settings button, which reports "could not check" rather than "up to date".
    /// </summary>
    private bool _lastLauncherCheckFailed;

    /// <summary>A self-update check is running; the online edge does not start another.</summary>
    private bool _launcherCheckInFlight;

    private async Task CheckForLauncherUpdateInnerAsync(bool force = false)
    {
        // skippedTag is intentionally empty: the persistent "skip this version"
        // suppression was removed. Users were hitting Cancel on the auto-modal
        // and then never being reminded (SkippedLauncherTag silenced the tag
        // forever), so they stayed on old versions. Now an available update
        // surfaces a persistent, non-invasive PILL in the title bar that
        // reminds on EVERY launch until the user actually updates. The SemVer
        // guard inside EvaluateUpdate still gates "remote strictly newer than
        // installed", so this never offers a same/older version. Passing ""
        // also recovers users who previously dismissed (their stale persisted
        // SkippedLauncherTag is no longer read).
        // THE SAVED TAG CAN DESCRIBE A DIFFERENT FILE. The config lives in %LocalAppData%
        // and is deliberately decoupled from where the .exe sits, so downloading an older
        // release by hand leaves a tag from the newer one behind — and then nothing can be
        // offered ever again, because the launcher believes it is already on the newest.
        // Measured from a real report: the line below printed 'v1.0.13' beside an
        // AssemblyVersion of 1.0.12.0, and the check quietly concluded there was nothing to do.
        //
        // The stored tag is re-stamped from the binary. The cached ETag no longer has to go
        // with it: it is cached WITH the release it fingerprints and only sent when that
        // release is not newer than this binary (LauncherUpdateService.ShouldSendCachedETag),
        // so a 304 cannot answer for a binary it was never about. Dropping it here was not
        // enough anyway — the startup gate had already sent it, and its "nothing newer" was
        // saved straight back below (a player's v1.0.15b copy, stuck for good).
        var informationalTag = LauncherUpdateService.CurrentInformationalTag;
        if (LauncherUpdateService.SavedTagContradictsBinary(
                _config.LastInstalledLauncherTag, informationalTag))
        {
            DiagnosticLog.Write(
                $"Launcher self-update: saved tag '{_config.LastInstalledLauncherTag}' does not " +
                $"match the running binary '{informationalTag}' — trusting the binary and " +
                "re-stamping the tag.");
            _config.LastInstalledLauncherTag = informationalTag;
            // Best-effort, like the ETag pair below: a config the antivirus holds open must not
            // throw out of this method before the pill and the multiplayer gate are decided.
            // The in-memory value stays, so the next successful Save persists it.
            try { _config.Save(); }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Launcher self-update: could not save the re-stamped tag ({ex.Message}).");
            }
        }

        // The startup auto-update gate runs before this window exists and asks GitHub exactly
        // this question. Re-asking two seconds later would spend two of the 60 unauthenticated
        // requests an hour that the ETag machinery exists to conserve - so take its answer when
        // it has one. Never on the FORCED path: that one deliberately bypasses the ETag because
        // somebody asked for a real answer now.
        var handedOver = force ? null : App.TakeStartupUpdateCheck();
        if (handedOver != null)
            DiagnosticLog.Write("Launcher self-update: using the check the startup gate made.");

        var result = handedOver ?? await LauncherUpdateService.CheckAsync(
            lastInstalledTag: _config.LastInstalledLauncherTag,
            skippedTag: "",
            // Forced: no If-None-Match, so a 304 cannot answer for us.
            cachedETag: force ? "" : _config.LauncherReleaseETag,
            cachedETagTag: force ? "" : _config.LauncherReleaseTag);

        // Whatever the answer — an update pending included — remember GitHub's ETag together
        // with the release it fingerprints, so the next check of ANY copy sharing this config
        // can tell whether a 304 is the truth for it. A failed check hands the cached pair back
        // unchanged, and an ETag with no release is not stored at all.
        if (LauncherUpdateService.ReleaseETagToPersist(result) is { } release
            && (!string.Equals(release.ETag, _config.LauncherReleaseETag, StringComparison.Ordinal)
                || !string.Equals(release.Tag, _config.LauncherReleaseTag, StringComparison.Ordinal)))
        {
            _config.LauncherReleaseETag = release.ETag;
            _config.LauncherReleaseTag = release.Tag;
            // Best-effort: this runs on most launches of an outdated copy and BEFORE the pill,
            // the bell and the multiplayer gate below. A throw here (a sharing violation, a
            // read-only config) used to leave the whole session without any of the three.
            try
            {
                _config.Save();
                DiagnosticLog.Write($"Launcher self-update: cached the ETag of release {release.Tag}.");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Launcher self-update: could not cache the ETag of release {release.Tag} ({ex.Message}).");
            }
        }

        // No answer is not "no": a failed check must leave the pill, the pending update and the
        // multiplayer gate exactly as they were. Treating it as "nothing newer" cleared all three
        // for the session — and a logon start before the network came up did exactly that.
        if (result.CheckFailed)
        {
            _lastLauncherCheckFailed = true;
            DiagnosticLog.Write(
                "Launcher self-update: could not check - the pill and the multiplayer gate stay as they were.");
            return;
        }
        _lastLauncherCheckFailed = false;

        if (!result.UpdateAvailable)
        {
            // The CONCLUSION, which this log never carried. The line above records what the
            // check was told; without this one a bundle shows the inputs and nothing about
            // what was decided, which is what made the report above take an afternoon.
            DiagnosticLog.Write(
                $"Launcher self-update: nothing newer than '{result.CurrentVersion}'.");
            _pendingLauncherUpdate = null;
            LauncherUpdatePill.Visibility = Services.LauncherUpdateGate.PillShown(
                ConnectivityState.IsOffline, _pendingLauncherUpdate) ? Visibility.Visible : Visibility.Collapsed;
            RefreshPillPulse();
            ApplyMultiplayerUpdateGate();
            return;
        }

        // An update IS pending. Its ETag was cached above with its tag, and that cannot hide
        // the pill next launch (the "appeared once then never again" bug the old code cleared
        // the ETag for): a release newer than this binary is exactly the one whose ETag is
        // never sent, so every launch gets the full payload until the update is taken.

        // Surface the persistent pill instead of popping a modal. The user
        // opens the dialog when ready via LauncherUpdatePill_Click.
        _pendingLauncherUpdate = result;
        ApplyLauncherUpdatePillText(result);
        LauncherUpdatePill.Visibility = Services.LauncherUpdateGate.PillShown(
            ConnectivityState.IsOffline, _pendingLauncherUpdate) ? Visibility.Visible : Visibility.Collapsed;
        RefreshPillPulse();
        // Also surface it in the bell (deduped per tag) so it's discoverable from the
        // notification history, not just the pill. Click → the self-update dialog.
        _notifications.RaiseLauncherUpdate(
            result.RemoteTag,
            NoticeText.Of("NotifLauncherUpdateTitle"),
            NoticeText.Of("NotifLauncherUpdateBody", result.LatestVersion));
        DiagnosticLog.Write($"Launcher update {result.RemoteTag} available — showing persistent pill.");

        // And multiplayer closes until it is taken. Every release is mandatory there — see
        // Services/LauncherUpdateGate for the rule and the maintainer's switch.
        ApplyMultiplayerUpdateGate();

        // Only when something demanded it. The pill is deliberately non-invasive everywhere
        // else — a modal on every launch is what the pill replaced.
        if (force) LauncherUpdatePill_Click(this, new RoutedEventArgs());
    }

    /// <summary>
    /// Multiplayer follows the pill: covered while an update is pending, open otherwise.
    /// Offline counts as "nothing pending" — the pill hides there too, because the download
    /// it points at needs the network, and so does every room.
    /// </summary>
    private void ApplyMultiplayerUpdateGate()
    {
        if (MultiplayerView == null) return;
        var pending = LauncherUpdatePill?.Visibility == Visibility.Visible ? _pendingLauncherUpdate : null;
        MultiplayerView.SetLauncherUpdateGate(
            Services.LauncherUpdateGate.RequiredVersion(pending, App.NoUpdateGate),
            Services.LauncherUpdateService.CurrentInformationalTag);
    }

    /// <summary>
    /// Opens the launcher self-update dialog when the user clicks the title-bar
    /// pill. Accepting downloads + relaunches (the dialog owns that, persisting
    /// LastInstalledLauncherTag); cancelling just closes the dialog and leaves
    /// the pill visible on purpose — no persistent skip, so the reminder returns
    /// next launch until the user updates.
    /// </summary>
    private void LauncherUpdatePill_Click(object sender, RoutedEventArgs e) => OpenLauncherUpdateDialog(startNow: false);

    private void OpenLauncherUpdateDialog(bool startNow)
    {
        if (_pendingLauncherUpdate == null) return;
        var dialog = new LauncherUpdateDialog(_pendingLauncherUpdate, _config,
            inMatch: () => _isGameRunning || MultiplayerView?.IsMatchActive == true,
            modBusy: () => _operatingModId != null && _operationIsBackgroundable
                ? ModRegistry.Find(_operatingModId)?.DisplayName ?? _operatingModId : null,
            preview: _previewPendingUpdate ? "idle" : null,
            startNow: startNow)
        { Owner = this };
        dialog.ShowDialog();
        ApplyLauncherUpdatePillText(_pendingLauncherUpdate);
    }

    /// <summary>Design 77k. Once the file is downloaded and checked the pill says so, and the
    /// dialog it opens starts on "ready" instead of downloading 170 MB again.</summary>
    private void ApplyLauncherUpdatePillText(LauncherUpdateService.UpdateCheckResult update, bool? staged = null)
    {
        var ready = staged ?? LauncherUpdateService.IsStaged(update.RemoteTag);
        // The template draws the arrow; Tag="ready" swaps in the restart one (design 110).
        LauncherUpdatePill.Tag = ready ? "ready" : null;
        LauncherUpdatePill.Content = Strings.Get(ready ? "LauncherUpdatePillReady" : "LauncherUpdatePill");
        LauncherUpdatePill.ToolTip = Strings.Get(ready ? "LauncherUpdatePillReadyTooltip" : "LauncherUpdatePillTooltip");
    }

    /// <summary>
    /// The pill beats (2026-11-14, the maintainer's call over design 110's halo alone, which read
    /// as too quiet): a double pulse of its size (1.08, then 1.05) with the halo breathing at the
    /// same time, 680 ms, then rest until the next beat 3.6 s later. Each beat is a FINITE
    /// animation and a timer starts the next: a clock that never stops makes WPF draw every frame
    /// for nobody (measured 2026-11-11, 65 redraws a second with the window idle). Stopped on hide
    /// via <see cref="StopLauncherUpdatePillPulse"/>.
    /// </summary>
    private void PulseLauncherUpdatePill()
    {
        StopLauncherUpdatePillPulse();
        BreatheLauncherUpdatePill();
        _pillBreathTimer = new System.Windows.Threading.DispatcherTimer { Interval = PillBreathPeriod };
        _pillBreathTimer.Tick += (_, _) => BreatheLauncherUpdatePill();
        _pillBreathTimer.Start();
    }

    /// <summary>One beat, then rest until the next.</summary>
    internal static readonly TimeSpan PillBreathLength = TimeSpan.FromMilliseconds(680);
    internal static readonly TimeSpan PillBreathPeriod = TimeSpan.FromMilliseconds(3600);

    private void BreatheLauncherUpdatePill()
    {
        StopPillBreathClocks();
        System.Windows.Media.Animation.AnimationClock Beat(params (double Value, double Ms)[] keys)
        {
            var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                Duration = PillBreathLength,
                // Back to the resting value when the beat ends, and nothing left running.
                FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
            };
            var ease = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };
            foreach (var (value, ms) in keys)
                a.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(value,
                    System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), ease));
            // Same frame-rate cap as the rank badges.
            System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(a, WarsOfLibertyLauncher.Controls.RankBadge.FrameRate);
            return a.CreateClock();
        }
        // Owned clocks, stopped through their controller (the animation-clock rule in .claude/rules/ui-layout.md).
        var clocks = new System.Collections.Generic.List<System.Windows.Media.Animation.AnimationClock>();
        (double, double)[] size = { (1.0, 0), (1.08, 160), (1.0, 340), (1.05, 500), (1.0, 680) };
        var grow = Beat(size);
        var growToo = Beat(size);
        LauncherUpdatePillScale.ApplyAnimationClock(System.Windows.Media.ScaleTransform.ScaleXProperty, grow);
        LauncherUpdatePillScale.ApplyAnimationClock(System.Windows.Media.ScaleTransform.ScaleYProperty, growToo);
        clocks.Add(grow);
        clocks.Add(growToo);
        foreach (var part in PillHaloParts())
        {
            // The halo flares with each pulse (the ring from .16 up to .30) and the glow dips between them.
            var clock = part.Name == "PillRing"
                ? Beat((0.16, 0), (0.30, 160), (0.16, 340), (0.26, 500), (0.16, 680))
                : Beat((1.0, 0), (0.55, 340), (0.85, 500), (1.0, 680));
            part.ApplyAnimationClock(UIElement.OpacityProperty, clock);
            clocks.Add(clock);
        }
        _pillPulseClocks = clocks.ToArray();
    }

    /// <summary>The breath being drawn, or null.</summary>
    private System.Windows.Media.Animation.AnimationClock[]? _pillPulseClocks;

    /// <summary>What starts each breath; null while the pill is not breathing.</summary>
    private System.Windows.Threading.DispatcherTimer? _pillBreathTimer;

    private bool _pillPulseHooked;

    /// <summary>
    /// The pill breathes only while somebody can see it: shown, the window on screen and not
    /// minimized, and the launcher in front — the same rule the rank badges follow
    /// (<c>RankBadge.ShouldRun</c>), for the same reason: a looping animation costs a frame per
    /// frame whether or not anybody is looking, and the launcher spends hours in the tray.
    /// The only way the pill is started or stopped, so the rule cannot be skipped.
    /// </summary>
    private void RefreshPillPulse()
    {
        if (!_pillPulseHooked)
        {
            _pillPulseHooked = true;
            IsVisibleChanged += (_, _) => RefreshPillPulse();
            StateChanged += (_, _) => RefreshPillPulse();
            // Under the pointer the halo holds still at its hover strength (design 110).
            LauncherUpdatePill.MouseEnter += (_, _) => RefreshPillPulse();
            LauncherUpdatePill.MouseLeave += (_, _) => RefreshPillPulse();
            if (Application.Current != null)
            {
                // After App's own handlers, which set RankBadge.AppActive: subscribed later.
                Application.Current.Activated += (_, _) => RefreshPillPulse();
                Application.Current.Deactivated += (_, _) => RefreshPillPulse();
            }
            // A PC measured to draw too slowly turns every light off; the pill is one of them.
            WarsOfLibertyLauncher.Controls.RankBadge.ReducedEffectsChanged += RefreshPillPulse;
        }

        var run = LauncherUpdatePill?.Visibility == Visibility.Visible
                  && !LauncherUpdatePill.IsMouseOver
                  && !WarsOfLibertyLauncher.Controls.RankBadge.ReducedEffects
                  && WarsOfLibertyLauncher.Controls.RankBadge.ShouldRun(
                      WarsOfLibertyLauncher.Controls.RankBadge.AppActive, IsLoaded, IsVisible, WindowState);
        if (run && _pillBreathTimer == null) PulseLauncherUpdatePill();
        else if (!run && _pillBreathTimer != null) StopLauncherUpdatePillPulse();
    }

    /// <summary>
    /// Stops the looping pill breath and returns the halo to its resting strength. Called
    /// when the pill is hidden so no animation clock lingers on a Collapsed element —
    /// which only holds because the clocks are STOPPED here, not merely detached.
    /// </summary>
    private void StopLauncherUpdatePillPulse()
    {
        _pillBreathTimer?.Stop();
        _pillBreathTimer = null;
        StopPillBreathClocks();
    }

    private void StopPillBreathClocks()
    {
        foreach (var clock in _pillPulseClocks ?? Array.Empty<System.Windows.Media.Animation.AnimationClock>())
            clock.Controller?.Stop();
        _pillPulseClocks = null;
        LauncherUpdatePillScale?.ApplyAnimationClock(System.Windows.Media.ScaleTransform.ScaleXProperty, null);
        LauncherUpdatePillScale?.ApplyAnimationClock(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
        foreach (var part in PillHaloParts())
            part.ApplyAnimationClock(UIElement.OpacityProperty, null);
    }

    /// <summary>The ring and the glow inside the pill's template, or none before it is applied.</summary>
    private FrameworkElement[] PillHaloParts()
    {
        if (LauncherUpdatePill == null) return Array.Empty<FrameworkElement>();
        LauncherUpdatePill.ApplyTemplate();
        return new[] { "PillRing", "PillGlow" }
            .Select(n => LauncherUpdatePill.Template?.FindName(n, LauncherUpdatePill) as FrameworkElement)
            .Where(e => e != null).Select(e => e!).ToArray();
    }

    private async Task CheckAsync(string? forceInstallPath = null)
    {
        // Only a real (non-checkOnly) busy state blocks re-entry. Rapid mod
        // switches need to start a fresh CheckAsync even if the previous
        // mod's CheckAsync hasn't fully unwound yet — the writeback guard
        // below skips stale results so the second call wins safely.
        if (_isBusy && !_isCheckOnly) return;
        // Snapshot the active profile so a mod switch mid-await can be
        // detected before we write check results back to UI fields that
        // would otherwise belong to the new mod.
        var profileAtStart = _updateService.Profile.Id;

        // Fast path: if we've already run a full check for this mod in this
        // session, replay the cached result synchronously. Skips the 1-2s
        // network round-trip on every revisit so rapid mod switching is
        // genuinely instant after the first visit to each mod. SKIPPED when the
        // user just picked a folder (forceInstallPath) — that must re-detect the
        // install from the chosen path, not replay a stale "not installed".
        if (forceInstallPath == null
            && _checkResultCache.TryGetValue(profileAtStart, out var cached))
        {
            // Sanity: drop the cache entry if the on-disk state visibly
            // disagrees (cache said "installed" but the new UpdateService's
            // constructor fast-path didn't find the install — user moved
            // or deleted files since). Falling through to the network
            // path re-discovers the truth.
            bool diskAgrees = !cached.IsValidInstall
                || !string.IsNullOrEmpty(_updateService.InstallPath);
            if (diskAgrees)
            {
                DiagnosticLog.Write($"CheckAsync cache hit for '{profileAtStart}'.");
                ApplyCheckResult(cached);
                return;
            }
            DiagnosticLog.Write(
                $"CheckAsync cache evicted for '{profileAtStart}': install path missing on disk.");
            ForgetCheckResult(profileAtStart);
        }

        SetBusy(true, checkOnly: true);
        _cts = new CancellationTokenSource();
        int epochAtStart = _checkCacheEpoch;

        try
        {
            var statusReporter = new Progress<string>(SetStatus);
            var result = await _updateService.CheckAsync(statusReporter, _cts.Token, forceInstallPath);

            if (!string.Equals(_updateService.Profile.Id, profileAtStart, StringComparison.OrdinalIgnoreCase))
            {
                // The answer still describes that mod: keep it, so going back to it does not wait
                // for the network again (a quick switch away used to throw a 3-s check away).
                if (!result.Degraded && epochAtStart == _checkCacheEpoch)
                    _checkResultCache.TryAdd(profileAtStart, result);
                DiagnosticLog.Write(
                    $"CheckAsync stale: started for '{profileAtStart}', " +
                    $"active is now '{_updateService.Profile.Id}'. Result kept for later, not shown.");
                return;
            }

            // Cache so the next visit to this mod is sync — but NEVER cache a degraded
            // offline result (network was unreachable), or the synchronous cache
            // fast-path above would replay it all session and never surface the real
            // updates once we're back online. ApplyCheckResult still runs either way,
            // so PLAY renders from the local install state.
            if (!result.Degraded)
                _checkResultCache[profileAtStart] = result;
            ApplyCheckResult(result);
            // The check found an "in use" translation the disk proved wasn't applied and
            // cleared it: an open Language tab must stop showing it as active.
            if (_updateService.StaleTranslationCleared)
                _modPropertiesDialog?.RefreshLanguageTab();
        }
        catch (OperationCanceledException)
        {
            SetStatus(Strings.Get("StatusCancelledCheck"));
        }
        catch (Exception ex)
        {
            SetStatus($"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Writes a CheckResult's data into all the UI controls + state fields
    /// that depend on it. Pulled out of CheckAsync so the cached-replay
    /// fast path and the post-network slow path share exactly the same
    /// rendering logic — no chance of drift between the two.
    /// </summary>
    /// <summary>
    /// True when the user has pinned this mod to its currently-installed version
    /// (<see cref="ModState.PinnedVersion"/> == the detected version). While
    /// pinned, the launcher PAUSES update prompts: the PLAY button stays "Play"
    /// instead of flipping to "Update", and the secondary Update button is hidden.
    /// The user opted to keep playing this version; they resume updates from Mod
    /// Properties. Nothing is auto-updated either way — this only hides the prompt.
    /// </summary>
    private bool IsUpdatePausedByPin(UpdateService.CheckResult result)
    {
        var pinned = _config.GetState(_updateService.Profile.Id).PinnedVersion;
        if (string.IsNullOrEmpty(pinned)) return false;
        var cur = result.CurrentVersion?.Ver;
        return !string.IsNullOrEmpty(cur)
            && string.Equals(pinned, cur, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <see cref="IsUpdatePausedByPin"/> for the active mod as the last check left it, for the
    /// places that act on <c>_pendingDownloads</c> without a result in hand.
    /// </summary>
    private bool ActiveModPausedByPin()
    {
        var pinned = _config.GetState(_updateService.Profile.Id).PinnedVersion;
        var cur = _updateService.CurrentVersion?.Ver;
        return !string.IsNullOrEmpty(pinned) && !string.IsNullOrEmpty(cur)
            && string.Equals(pinned, cur, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The last check result painted, for the automatic mod update's facts.</summary>
    private UpdateService.CheckResult? _lastCheckResult;

    private void ApplyCheckResult(UpdateService.CheckResult result)
    {
        _lastCheckResult = result;
        // When the mod has more than one registered copy, prefix the active
        // install's path with its label so the user always sees WHICH copy is
        // active (e.g. "[Wars of Liberty (2)]  C:\…"). Single-install shows just
        // the path, exactly as before.
        var activeSt = _config.GetActiveState();
        InstallPathText.Text =
            activeSt.HasMultipleInstalls && !string.IsNullOrEmpty(_updateService.InstallPath)
                ? $"[{CopyDisplayLabel(null, _updateService.InstallPath)}]  {PathDisplay.CompactPathMiddle(_updateService.InstallPath, 64)}"
                : (_updateService.InstallPath ?? "(not detected)");

        _modIsInstalled = result.IsValidInstall;

        // "Search for my install" affordance: shown on the hero next to Install
        // ONLY when an isolated-folder mod (WoL) reads as not-installed — so a
        // user who already has it can point the launcher at it instead of
        // re-downloading. Hidden by default here; the not-installed branches
        // below flip it on. Never for the stock game.
        DashboardSearchInstallButton.Visibility = Visibility.Collapsed;

        // Backstop for the "update finished" bell: if the detected installed version
        // advanced since we last recorded it, raise it here in the USER's own session
        // (covers an elevated / other-profile apply that couldn't write this user's
        // bell, and install/repair paths that don't go through ApplyAsync). Idempotent
        // with the direct raise in ApplyAsync. Skipped for offline/degraded results.
        ReconcileUpdateFinishedNotification(result);

        // Once the mod is confirmed installed, make sure its desktop / Start
        // Menu shortcut points at a real .ico. Older installs wrote the cached
        // .png path into the shortcut's IconLocation, which Windows can't
        // render (it falls back to the exe icon = "no mod icon"). This is the
        // shared check-result path (cache replay + network), so it covers
        // startup, mod switch, post-install and post-repair. Once per mod per
        // session, off the UI thread (COM + disk), best-effort.
        if (result.IsValidInstall
            && !string.IsNullOrEmpty(_updateService.InstallPath)
            && _shortcutHealAttempted.Add(_updateService.Profile.Id))
        {
            var healProfile = _updateService.Profile;
            var healInstallPath = _updateService.InstallPath!;
            _ = Task.Run(() =>
                Services.NativeInstallService.TryHealShortcutIcons(healProfile, healInstallPath));
        }

            // Non-WoL-style mods don't have the WoL updater pipeline (version
            // detection, UpdateInfo.xml, .tar.xz patches), so we short-circuit
            // before any of the WoL-specific branching. Inside this branch the
            // Install button's enabled state depends on whether the launcher
            // can actually perform the install:
            //
            //   * GitHubReleases  — yes, the launcher downloads the modder's
            //                       pinned release .zip and overlays it. The
            //                       Install button is enabled and routes
            //                       through InstallGitHubReleasesAsync.
            //   * DelegatedExternal / Manual — no, the mod's own installer or
            //                       a manual download is the right channel.
            //                       Install is shown disabled so the user
            //                       knows it's not actionable from here.
            //
            // Verify/Repair are gated by _modIsInstalled inside MoreButton_Click
            // — we don't touch their visibility here.
        if (_updateService.Profile.UpdateMechanism != ModUpdateMechanism.WolPatcher)
        {
            ActionPanelControl.UpdateButton.Visibility = Visibility.Collapsed;
            RefreshIdlePanel();

            bool launcherCanInstall =
                _updateService.Profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases;

            if (result.IsValidInstall)
            {
                // GitHubReleases: surface the update on the PRIMARY CTA when the
                // installed tag differs from the effective latest. The re-overlay
                // (download + extract on top + deletion) runs through
                // RepairInstallAsync(asUpdate: true).
                var ghCur = result.CurrentVersion?.Ver;
                var ghLatest = result.LatestVersion?.Ver;
                bool isGh =
                    _updateService.Profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases;
                // Delegated to the shared judge so the dashboard, the Properties dialog and
                // the Workshop row cannot answer this question three different ways again.
                var ghOfferKind = Services.UpdateVerdict.Evaluate(
                    result, _updateService.Profile, _config.GetState(_updateService.Profile.Id));
                bool ghHasNewer =
                    isGh && ghOfferKind is Services.UpdateVerdict.UpdateOffer.UpdateAvailable
                                        or Services.UpdateVerdict.UpdateOffer.PausedByPin;

                // Installed version UNKNOWN on a valid install. This is the normal
                // state of a DETECTED GitHubReleases mod: the version is only ever
                // stamped when the launcher itself installs/updates/repairs (there
                // are no file hashes to deduce it from, unlike WolPatcher), so a mod
                // found on disk by the content probe has an empty LastKnownVersion —
                // and with nothing to compare, the Update button used to stay hidden
                // FOREVER. Offer the update anyway: for GitHubReleases it's a
                // re-overlay in PLACE (RepairInstallAsync(asUpdate:true)), not the
                // destructive from-scratch reinstall we never push, and its tail
                // stamps LastKnownVersion — so one click also self-heals the state.
                bool ghUnknownInstalled =
                    isGh && ghOfferKind == Services.UpdateVerdict.UpdateOffer.VersionUnknown;
                bool ghOffer = ghHasNewer || ghUnknownInstalled;
                // The user can pause the prompt by pinning their version (Fase 0).
                // (Never fires for ghUnknownInstalled: the pin needs a known CurrentVersion,
                // so the ghCur! below stays safe.)
                bool ghPaused = isGh && ghOfferKind == Services.UpdateVerdict.UpdateOffer.PausedByPin;
                bool ghUpdate = ghOffer && !ghPaused;

                // The primary CTA BECOMES "Update" — same rule WolPatcher already
                // follows ("when patches are pending, the primary CTA IS update").
                // This is load-bearing, not cosmetic: ActionPanelControl lives
                // inside LegacyPlayContent, which is Collapsed, so its UpdateButton
                // can NEVER be seen. Only what SetPrimaryAction mirrors into the
                // dashboard is on screen — without this line a GitHubReleases mod
                // has no reachable way to update at all.
                SetPrimaryAction(ghUpdate ? PrimaryAction.Update : PrimaryAction.Play);
                if (ghUpdate) ScheduleAutoUpdate(TimeSpan.FromSeconds(5));

                // Kept in sync for the (hidden) legacy panel + the menus that read it.
                ActionPanelControl.UpdateButton.Visibility =
                    ghUpdate ? Visibility.Visible : Visibility.Collapsed;

                SetStatus(ghUpdate
                    ? Strings.Format(
                        // Don't claim their copy is outdated when we don't know what
                        // they have — only that a newer-or-equal release exists.
                        ghUnknownInstalled
                            ? "StatusGhVersionUnknownCanUpdate"
                            : TestChannel.IsTest(_config.GetState(_updateService.Profile.Id), ghLatest)
                                ? "StatusTestVersionAvailable"
                                : "StatusUpdateAvailableGh",
                        ghLatest!)
                    : ghPaused
                        ? Strings.Format("StatusUpdatePausedPinned", ghCur!)
                        : Strings.Format(
                            _updateService.Profile.IsStockGame
                                ? "StatusStockReady"
                                : "StatusReadyExternalUpdates",
                            _updateService.Profile.DisplayName));
            }
            else if (_updateService.Profile.IsStockGame)
            {
                // Detect-only base game we couldn't locate on disk. There's
                // nothing for the launcher to install — point the user at
                // their store/disc and leave PLAY disabled until it's found.
                SetPrimaryAction(PrimaryAction.Play, enabled: false);
                SetStatus(Strings.Format(
                    "StatusStockNotDetected", _updateService.Profile.DisplayName));
            }
            else if (launcherCanInstall)
            {
                SetPrimaryAction(PrimaryAction.Install);
                SetStatus(Strings.Get("StatusNotInstalled"));
                MaybeShowSearchInstall();
            }
            else
            {
                SetPrimaryAction(PrimaryAction.Install, enabled: false);
                SetStatus(Strings.Format(
                    "StatusModNotInstalledExternal", _updateService.Profile.DisplayName));
            }

            _pendingDownloads = new();
            MaybeResetProgressUI();
            return;
        }

        // From here down: WoL-specific path.

        if (!result.IsValidInstall)
        {
            // No installation detected — primary becomes "Install".
            SetStatus(Strings.Get("StatusNotInstalled"));
            SetPrimaryAction(PrimaryAction.Install);
            MaybeShowSearchInstall();
            _pendingDownloads = new();
            ActionPanelControl.UpdateButton.Visibility = Visibility.Collapsed;
            RefreshIdlePanel();
            return;
        }

        RefreshIdlePanel();

        // Sanity check: WoL is installed, but is age3y.exe reachable?
        // If the user installed WoL outside of an AoE3 folder, the mod
        // files are on disk but the engine will never load them. Warn
        // them once per session so they can fix it.
        if (!_warnedAboutBrokenInstall
            && !Services.AoE3Detector.LooksLikeInsideAoE3(_updateService.InstallPath!)
            && GameLauncher.Find(_config, _updateService.InstallPath, _updateService.Profile) == null)
        {
            _warnedAboutBrokenInstall = true;
            ThemedConfirmDialog.Notice(this,
                Strings.Format(
                    "DlgBrokenInstallTitle", _updateService.Profile.DisplayName),
                Strings.Format(
                    "DlgBrokenInstallBody",
                    _updateService.InstallPath,
                    _updateService.Profile.DisplayName),
                ConfirmTone.Caution);
        }

        _pendingDownloads = result.PendingDownloads;

        // Two distinct cases for "the user has the WoL folder on disk":
        //   a) Version detected (CurrentVersion != null): the install is
        //      legit — primary is Play, and Update appears as a separate
        //      secondary button when there are patches to apply.
        //   b) Version is null ("?"): the data files don't match any known
        //      version. Bringing them up to current means downloading the
        //      full chain — that's a fresh install, not an update. Primary
        //      becomes Install and the Update button stays hidden.
        bool versionKnown = result.CurrentVersion != null;
        // While the user is pinned to their installed version (Fase 0), pause the
        // prompt: hide the secondary Update button and (below) keep PLAY as Play.
        bool updatePaused = IsUpdatePausedByPin(result);
        ActionPanelControl.UpdateButton.Visibility =
            (versionKnown && _pendingDownloads.Count > 0 && !updatePaused)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (!versionKnown && result.IsValidInstall)
        {
            // A VALID install (marker present) whose version we couldn't identify —
            // e.g. a transiently short/truncated or offline UpdateInfo, or a
            // fall-back to an ancient mirror. NEVER push a destructive from-scratch
            // reinstall: the mod is on disk and playable. Keep PLAY, show a neutral
            // note, and DROP the pending list (those "updates" came from a stale
            // UpdateInfo — acting on them would be a downgrade). Repair/reinstall
            // stays available via the gear menu for anyone who actually wants it.
            DiagnosticLog.Write(
                "Valid install with unrecognized version — keeping Play (not offering a reinstall).");
            _pendingDownloads = new();
            SetStatus(Strings.Get("StatusInstalledVersionUnknown"));
            SetPrimaryAction(PrimaryAction.Play);
            MaybeResetProgressUI();
        }
        else if (!versionKnown)
        {
            long totalBytes = 0;
            foreach (var d in _pendingDownloads) totalBytes += d.Size;
            SetStatus(Strings.Format(
                "StatusUpdatesAvailable",
                _pendingDownloads.Count,
                FormatBytes(totalBytes)));
            SetPrimaryAction(PrimaryAction.Install);
            MaybeResetProgressUI();
        }
        else if (_pendingDownloads.Count == 0)
        {
            bool onLatest = result.CurrentVersion?.Ver == result.LatestVersion?.Ver;
            if (onLatest)
            {
                SetStatus(Strings.Format("StatusUpToDate", result.CurrentVersion?.Ver));
            }
            else
            {
                SetStatus(Strings.Format(
                    "StatusVersionTooOld",
                    _updateService.Profile.DisplayName,
                    result.CurrentVersion?.Ver,
                    result.LatestVersion?.Ver,
                    _updateService.Profile.OfficialWebsite));
            }
            SetPrimaryAction(PrimaryAction.Play);
            MaybeResetProgressUI();
        }
        else if (updatePaused)
        {
            // User pinned this version: patches exist but we don't push them.
            // PLAY stays Play (not Update) so they keep playing their version,
            // and the status explains updates are paused (resume in Mod Properties).
            SetStatus(Strings.Format("StatusUpdatePausedPinned", result.CurrentVersion?.Ver));
            SetPrimaryAction(PrimaryAction.Play);
            MaybeResetProgressUI();
        }
        else
        {
            long totalBytes = 0;
            foreach (var d in _pendingDownloads) totalBytes += d.Size;
            SetStatus(Strings.Format(
                "StatusUpdatesAvailable",
                _pendingDownloads.Count,
                FormatBytes(totalBytes)));
            // Version is known and patches are pending → primary
            // becomes UPDATE. Legacy design pointed primary at Play and
            // surfaced UPDATE as a secondary button (so the user could
            // still launch the old version), but that secondary button
            // lives inside LegacyPlayContent which is Visibility=
            // Collapsed in the cinema dashboard — it was effectively
            // hidden, leaving the user with no way to apply patches.
            // Mirroring Steam's behaviour: when patches are pending,
            // the primary CTA IS update. PlayButton_Click's switch
            // routes PrimaryAction.Update through
            // ApplyUpdateWithElevationCheckAsync, so the wiring is
            // already in place.
            SetPrimaryAction(PrimaryAction.Update);
            MaybeResetProgressUI();
            // "Update mods automatically": applied by itself once nothing stands in the way.
            ScheduleAutoUpdate(TimeSpan.FromSeconds(5));
        }

        // Notification bell: raise an "update available" item for the ACTIVE mod
        // when a newer version exists and the user hasn't pinned it. Deduped per
        // (mod, latest-version) inside NotificationCenter, so re-checks are quiet.
        // Skipped while pinned (updatePaused) or when the version is unknown
        // (CurrentVersion null = fresh install, not an update).
        MaybeNotifyUpdateAvailable(
            _updateService.Profile, result.CurrentVersion?.Ver, result.LatestVersion?.Ver,
            _pendingDownloads.Count, versionKnown, updatePaused);
    }

    /// <summary>
    /// Raise an "update available" notification (deduped) when a mod has a newer
    /// version the launcher can surface. Shared by the active-mod check
    /// (<see cref="ApplyCheckResult"/>) and the background sweep of other
    /// installed mods. No-op while pinned or when the installed version is unknown.
    /// </summary>
    private void MaybeNotifyUpdateAvailable(
        ModProfile profile, string? currentVer, string? latestVer,
        int pendingCount, bool versionKnown, bool updatePaused)
    {
        if (!versionKnown || updatePaused) return;
        bool hasNewer = !string.IsNullOrEmpty(latestVer)
            && !string.Equals(currentVer, latestVer, StringComparison.OrdinalIgnoreCase);
        bool canApply = pendingCount > 0;
        if (!hasNewer && !canApply) return;
        // A mod that is not open: the automatic update looks at it next (MainWindow.AutoUpdateMods.cs).
        NoteBehindForAutoUpdate(profile);
        var ver = latestVer ?? "";
        // Already offered while on a test version, and the answer was to stay.
        var state = _config.GetState(profile.Id);
        if (TestChannel.Declined(state, currentVer, ver)) return;
        _notifications.RaiseUpdateAvailable(
            profile.Id, ver,
            NoticeText.Of(TestChannel.IsTest(state, ver) ? "NotifTestVersionTitle" : "NotifUpdateAvailableTitle"),
            NoticeText.Of("NotifUpdateAvailableBody", profile.DisplayName,
                string.IsNullOrEmpty(ver) ? "?" : ver));
    }

    // ------------------------------------------------------------------------
    // Pause / Cancel — only shown while a long operation is in progress
    // ------------------------------------------------------------------------

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        _isPaused = !_isPaused;
        _installerService.IsPaused = _isPaused;
        _updateService.IsPaused = _isPaused;
        // An update of a mod that is not on screen runs on its own service.
        OperatingService.IsPaused = _isPaused;
        if (_cloneService != null) _cloneService.Pause = _isPaused;
        if (_activeNativeInstaller != null) _activeNativeInstaller.Pause = _isPaused;

        if (_isPaused)
        {
            ProgressPanelControl.PauseButton.Content = Strings.Get("BtnResume");
            SetStatus(Strings.Get("StatusPaused"));
        }
        else
        {
            ProgressPanelControl.PauseButton.Content = Strings.Get("BtnPause");
            // Status will be overwritten by the next progress callback
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        // If currently paused, un-pause first so the cancellation can propagate
        if (_isPaused)
        {
            _isPaused = false;
            _installerService.IsPaused = false;
            _updateService.IsPaused = false;
            if (_activeNativeInstaller != null) _activeNativeInstaller.Pause = false;
        }
        // Cancel the running OP (its own token), not a background check's _cts. The
        // pause/cancel strip is only interactive while viewing the operating mod, so
        // _updateService above is that mod's service.
        _operatingCts?.Cancel();
    }

    /// <summary>
    /// Show or hide the pause/cancel buttons. Called at the start and end of
    /// long-running download operations.
    /// </summary>
    private void ShowDownloadControls(bool show)
    {
        if (show)
        {
            _isPaused = false;
            _installerService.IsPaused = false;
            _updateService.IsPaused = false;
            OperatingService.IsPaused = false;
            if (_activeNativeInstaller != null) _activeNativeInstaller.Pause = false;
            ProgressPanelControl.PauseButton.Content = Strings.Get("BtnPause");
            ProgressPanelControl.CancelButton.Content = Strings.Get("BtnCancel");
            // Pause + Cancel live inside the progress panel now. We toggle
            // the whole row; the individual button visibilities don't need
            // to be touched (they're always Visible inside the row).
            ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Visible;
        }
        else
        {
            ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Collapsed;
            _isPaused = false;
            _installerService.IsPaused = false;
            _updateService.IsPaused = false;
            if (_activeNativeInstaller != null) _activeNativeInstaller.Pause = false;
            // Note: we don't hide ProgressPanel itself. The caller transitions
            // to a final state (Completed / Error / Cancelled) and that
            // state owns the panel until the auto-revert timer fires.
        }
    }

    // ------------------------------------------------------------------------
    // Progress panel state machine — drives the inline progress card at the
    // top of the right panel during install/update/verify/repair. The card
    // appears when an operation starts, shows live bars/speed/step while it
    // runs, and stays visible with a Completed / Error / Cancelled message
    // + action buttons until the user dismisses it.
    // ------------------------------------------------------------------------

    private enum ProgressState { Idle, Running, Completed, Error, Cancelled }
    private ProgressState _progressState = ProgressState.Idle;

    /// <summary>
    /// Action to re-invoke when the user clicks "Retry" on an Error or
    /// Cancelled state. Set by the operation that started the panel; null
    /// means the retry button hides.
    /// </summary>
    private Func<Task>? _progressRetryAction;

    /// <summary>
    /// The mod and install the retry action was captured for. A retry re-reads the DISPLAYED
    /// mod, so after a switch it would repair a different mod than the one that failed; the
    /// click is refused instead.
    /// </summary>
    private (string ModId, string? InstallPath)? _progressRetryTarget;

    /// <summary>
    /// Auto-revert timer for the end states. After Completed we hold the
    /// banner briefly so the user notices, then flip back to Idle. For
    /// Error / Cancelled we wait longer so the Retry button stays in
    /// reach. Cancelled mid-operation by starting a new op (the start
    /// path stops the timer first).
    /// </summary>
    private System.Windows.Threading.DispatcherTimer? _autoRevertTimer;

    /// <summary>
    /// Brings the progress panel into "Running" mode. Hides the idle
    /// content (game-detected info) and shows the progress bars + headline.
    /// The panel itself never disappears — the bottom-left slot is always
    /// occupied by either Idle or Operation content.
    /// </summary>
    private void StartProgressPanel(
        ProgressOperation op,
        string title, string subtitle,
        string? bar1Label = null, string? bar2Label = null,
        Func<Task>? retry = null)
    {
        _progressState = ProgressState.Running;
        _progressRetryAction = retry;
        _progressRetryTarget = retry == null ? null : (OperatingService.Profile.Id, OperatingService.InstallPath);

        // Cancel any pending auto-revert from the previous op so the new
        // op's panel doesn't get yanked back to Idle mid-flight.
        StopAutoRevertTimer();

        SetProgressTone(op);

        // Operation layout: dot is on the left, title sits to its right
        // (the idle "centred title" mode is undone here). The 20px left
        // margin equals dot width + spacing so the title hugs the dot
        // instead of floating into it.
        ProgressPanelControl.ProgressTitleStack.HorizontalAlignment = HorizontalAlignment.Left;
        ProgressPanelControl.ProgressTitleStack.Margin = new Thickness(20, 0, 0, 0);

        ProgressPanelControl.ProgressPanelLabel.Text = LabelKeyForOperation(op);
        ProgressPanelControl.ProgressTitleText.Text = title;
        ProgressPanelControl.ProgressSubtitleText.Text = subtitle;
        ProgressPanelControl.ProgressStepText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        ProgressPanelControl.LblCurrentPatch.Text = Strings.Get(bar1Label ?? "ProgressBarDownload");
        ProgressPanelControl.LblOverall.Text = Strings.Get(bar2Label ?? "ProgressBarInstall");
        ProgressPanelControl.PatchBytesText.Text = "";
        ProgressPanelControl.OverallBytesText.Text = "";
        ProgressPanelControl.PatchProgress.Value = 0;
        ProgressPanelControl.OverallProgress.Value = 0;
        ProgressPanelControl.PatchProgress.IsIndeterminate = false;
        ProgressPanelControl.OverallProgress.IsIndeterminate = false;

        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Visible;
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressActionsRow.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Visibility = Visibility.Collapsed;
        // Note: we don't touch ProgressRunningActions here. The operation
        // flow calls ShowDownloadControls(true) BEFORE StartProgressPanel,
        // so the row is already visible by the time we get here — undoing
        // it now would hide Pause/Cancel for the whole run. End states
        // (Completed/Error/Cancelled) hide the row in their own setters.

        // Color-code the cinema dashboard progress strip per operation
        // (install=blue, update=gold, repair=amber, verify=lilac,
        // uninstall=red) so the user can read the operation type at
        // a glance from the bar gradient + icon colour.
        SetDashboardProgressTone(op);

        // Start the polling pump that mirrors the legacy panel into the
        // visible cinema-dashboard progress strip. The pump auto-stops
        // itself when the panel goes back to Idle.
        StartDashboardProgressPump();
    }

    /// <summary>
    /// Paints the cinema-dashboard progress bar + icon in the colour
    /// associated with a given operation. The bar gradient lives on
    /// ProgressBar.Foreground (the template binds PART_Indicator's
    /// Background to it), so swapping Foreground is the only thing
    /// needed to retint the indicator. Icon foreground + glyph follow
    /// the same operation so the eye reads "this is what's running"
    /// from both signals at once.
    /// </summary>
    private void SetDashboardProgressTone(ProgressOperation op)
    {
        if (DashboardProgressBar == null) return;

        var (gradientKey, toneKey, glyph) = op switch
        {
            ProgressOperation.Install   => ("ProgressGradientInstall",   "ToneInstall",   ""), // Download
            ProgressOperation.Update    => ("ProgressGradientUpdate",    "ToneUpdate",    ""), // Sync
            ProgressOperation.Repair    => ("ProgressGradientRepair",    "ToneRepair",    ""), // Repair
            ProgressOperation.Verify    => ("ProgressGradientVerify",    "ToneVerify",    ""), // CheckMark
            ProgressOperation.Uninstall => ("ProgressGradientUninstall", "ToneUninstall", ""), // Delete
            _                           => ("ProgressGradientUpdate",    "ToneUpdate",    ""),
        };

        try
        {
            DashboardProgressBar.Foreground = (System.Windows.Media.Brush)FindResource(gradientKey);
            var tone = (System.Windows.Media.Brush)FindResource(toneKey);
            if (DashboardProgressIcon != null)
            {
                DashboardProgressIcon.Text = glyph;
                DashboardProgressIcon.Foreground = tone;
            }
            if (DashboardProgressLabel != null) DashboardProgressLabel.Foreground = tone;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"SetDashboardProgressTone({op}) failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 200ms DispatcherTimer that copies legacy ProgressPanelControl state
    /// into the visible cinema dashboard while an operation is running.
    /// Polling beats threading a SyncDashboardProgress() call into every
    /// one of the ~20 progress-update sites scattered across the file
    /// (installs, downloads, extractions, uninstalls, repairs). The pump
    /// is cheap (text + value writes) and stops itself when ProgressState
    /// goes back to Idle, so it has zero cost outside of active ops.
    /// </summary>
    private System.Windows.Threading.DispatcherTimer? _dashboardProgressPump;
    private void StartDashboardProgressPump()
    {
        _dashboardProgressPump?.Stop();
        _dashboardProgressPump = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(200),
        };
        _dashboardProgressPump.Tick += (_, _) =>
        {
            SyncDashboardProgressFromLegacyPanel();
            if (_progressState == ProgressState.Idle)
            {
                _dashboardProgressPump?.Stop();
                _dashboardProgressPump = null;
            }
        };
        _dashboardProgressPump.Start();
        // Mirror immediately so the user doesn't see a 200ms lag at the
        // very start of an op.
        SyncDashboardProgressFromLegacyPanel();
    }

    /// <summary>
    /// Drops the panel out of any final-state banner and re-paints it
    /// with the current mod's idle status (Ready / Update available /
    /// Not installed / AoE3 missing). Called by the auto-revert timer
    /// or directly by the retry handler before starting a fresh run.
    /// </summary>
    private void RevertToIdle()
    {
        StopAutoRevertTimer();
        _progressState = ProgressState.Idle;
        _progressRetryAction = null;
        _progressRetryTarget = null;
        // Repaint the panel for the current mod state.
        RefreshIdlePanel();
    }

    /// <summary>
    /// Schedules a one-shot revert-to-Idle. Used after an end state
    /// (Completed / Error / Cancelled) so the panel doesn't stay frozen
    /// on the result forever.
    /// </summary>
    private void ScheduleAutoRevert(int seconds)
    {
        StopAutoRevertTimer();
        _autoRevertTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(seconds),
        };
        _autoRevertTimer.Tick += (_, _) => RevertToIdle();
        _autoRevertTimer.Start();
    }

    private void StopAutoRevertTimer()
    {
        _autoRevertTimer?.Stop();
        _autoRevertTimer = null;
    }

    /// <summary>
    /// Title-row label resource key for each operation — used in the small
    /// "PROGRESO DE …" header at the top of the panel.
    /// </summary>
    private static string LabelKeyForOperation(ProgressOperation op) => op switch
    {
        ProgressOperation.Install   => Strings.Get("ProgressLabelInstall"),
        ProgressOperation.Update    => Strings.Get("ProgressLabelUpdate"),
        ProgressOperation.Repair    => Strings.Get("ProgressLabelRepair"),
        ProgressOperation.Verify    => Strings.Get("ProgressLabelVerify"),
        ProgressOperation.Uninstall => Strings.Get("ProgressLabelUninstall"),
        _                           => Strings.Get("ProgressPanelHeader"),
    };

    /// <summary>
    /// How long the panel holds each end state before auto-reverting to
    /// Idle (game-detected info). Completed is brief — long enough to
    /// notice the green check; Error / Cancelled are longer so the user
    /// has time to click Retry.
    /// </summary>
    private const int CompletedHoldSeconds = 4;
    private const int ErrorHoldSeconds = 10;

    /// <summary>The strip's resting glyph (Segoe MDL2 CheckMark) — the same one MainWindow.xaml
    /// declares, restored when the panel returns to Idle.</summary>
    private const string IdleProgressGlyph = "";

    /// <summary>
    /// Transitions the panel to "Completed" — green banner. No action
    /// buttons (Play / Open folder are already in the sidebar). The panel
    /// auto-reverts to Idle after a brief hold.
    /// </summary>
    /// <summary>The headline key of the end state on screen, so a language change can say it
    /// again (2026-11-18: the strip kept the old language until it reverted to idle).</summary>
    private string? _progressEndHeadlineKey;

    /// <summary>The fixed words of the strip, in the current language: the idle label, or the
    /// end state's headline and message. A detail or an error text was formatted when it happened
    /// and stays as written.</summary>
    private void RepaintProgressEndLabels()
    {
        switch (_progressState)
        {
            case ProgressState.Completed when _progressEndHeadlineKey != null:
                ProgressPanelControl.ProgressTitleText.Text = Strings.Get(_progressEndHeadlineKey);
                ProgressPanelControl.ProgressMessageText.Text = Strings.Get("ProgressCompletedMessage");
                break;
            case ProgressState.Error:
                ProgressPanelControl.ProgressTitleText.Text = Strings.Get("ProgressTitleError");
                break;
            case ProgressState.Idle:
                RefreshIdleProgressPanel();
                return;
        }
        SyncDashboardProgressFromLegacyPanel();
    }

    private void ShowProgressCompleted(string headlineKey, string? detail = null)
    {
        _progressState = ProgressState.Completed;
        _progressEndHeadlineKey = headlineKey;
        ProgressPanelControl.ProgressTitleText.Text = Strings.Get(headlineKey);
        ProgressPanelControl.ProgressSubtitleText.Text = detail ?? "";
        ProgressPanelControl.ProgressStepText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Collapsed;
        PaintProgressMessage("#1f3a1f", "#3a8c3a", "#9bd99b");
        ProgressPanelControl.ProgressMessageText.Text = Strings.Get("ProgressCompletedMessage");
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Visible;

        ProgressPanelControl.ProgressActionsRow.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Visibility = Visibility.Collapsed;

        ScheduleAutoRevert(CompletedHoldSeconds);
    }

    /// <summary>
    /// Transitions the panel to "Error" — red banner + a single Retry
    /// button (which re-runs the captured retry action). Auto-reverts
    /// to Idle after a longer hold so the user has time to act.
    /// </summary>
    private void ShowProgressError(string errorMessage)
    {
        _progressState = ProgressState.Error;
        // The single funnel every failed operation goes through, so the error tone is
        // wired here rather than at each call site. Failures deliberately leave NO bell
        // item, which is why this sound can't hang off a NotificationKind.
        Services.SoundService.PlayError();
        ProgressPanelControl.ProgressTitleText.Text = Strings.Get("ProgressTitleError");
        // The strip's glyph is set per OPERATION when it starts, and a failed Verify left its
        // CHECKMARK beside "Operation failed". Say it with an error mark in the error colour.
        if (DashboardProgressIcon != null && DashboardProgressLabel != null
            && TryFindResource("ErrorBrush") is System.Windows.Media.Brush errorTone)
        {
            DashboardProgressIcon.Text = "";
            DashboardProgressIcon.Foreground = errorTone;
            DashboardProgressLabel.Foreground = errorTone;
        }
        ProgressPanelControl.ProgressSubtitleText.Text = "";
        ProgressPanelControl.ProgressStepText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Collapsed;
        PaintProgressMessage("#3a1a1a", "#8c3a3a", "#e63950");
        ProgressPanelControl.ProgressMessageText.Text = errorMessage;
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Visible;

        bool canRetry = _progressRetryAction != null;
        ProgressPanelControl.ProgressActionsRow.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Content = Strings.Get("BtnRetry");

        ScheduleAutoRevert(ErrorHoldSeconds);
    }

    /// <summary>
    /// Transitions the panel to "Cancelled" — yellow banner + Retry
    /// button. Same auto-revert behaviour as Error.
    /// </summary>
    private void ShowProgressCancelled()
    {
        _progressState = ProgressState.Cancelled;
        ProgressPanelControl.ProgressTitleText.Text = Strings.Get("ProgressTitleCancelled");
        ProgressPanelControl.ProgressSubtitleText.Text = "";
        ProgressPanelControl.ProgressStepText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressRunningActions.Visibility = Visibility.Collapsed;
        PaintProgressMessage("#3a2a1a", "#8c6c3a", "#d4a04a");
        ProgressPanelControl.ProgressMessageText.Text = Strings.Get("ProgressCancelledMessage");
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Visible;

        bool canRetry = _progressRetryAction != null;
        ProgressPanelControl.ProgressActionsRow.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanelControl.ProgressActionRetry.Content = Strings.Get("BtnRetry");

        ScheduleAutoRevert(ErrorHoldSeconds);
    }

    private void PaintProgressMessage(string bg, string border, string fg)
    {
        ProgressPanelControl.ProgressMessagePanel.Background = SafeBrush(bg, "#1f3a1f");
        ProgressPanelControl.ProgressMessagePanel.BorderBrush = SafeBrush(border, "#3a8c3a");
        ProgressPanelControl.ProgressMessagePanel.BorderThickness = new Thickness(1);
        ProgressPanelControl.ProgressMessageText.Foreground = SafeBrush(fg, "#9bd99b");
    }

    // ------------------------------------------------------------------------
    // Progress-panel button handlers
    // ------------------------------------------------------------------------

    /// <summary>
    /// Retry handler for Error / Cancelled states. Cancels the auto-revert
    /// timer, re-enters Running mode so progress shows fresh, and re-invokes
    /// the captured retry action. Errors during the retry surface as a
    /// new Error state (which restarts the timer).
    /// </summary>
    private async void ProgressActionRetry_Click(object sender, RoutedEventArgs e)
    {
        var retry = _progressRetryAction;
        if (retry == null) return;
        if (_progressRetryTarget is { } target
            && (!string.Equals(target.ModId, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase)
                || !ModState.PathEquals(target.InstallPath, _updateService.InstallPath)))
        {
            DiagnosticLog.Write($"Retry refused: captured for '{target.ModId}' at '{target.InstallPath}', now showing '{_updateService.Profile.Id}'.");
            RevertToIdle();
            return;
        }
        StopAutoRevertTimer();
        _progressState = ProgressState.Running;
        ProgressPanelControl.ProgressBarsGroup.Visibility = Visibility.Visible;
        ProgressPanelControl.ProgressMessagePanel.Visibility = Visibility.Collapsed;
        ProgressPanelControl.ProgressActionsRow.Visibility = Visibility.Collapsed;
        try { await retry(); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Retry failed: {ex}");
            ShowProgressError(ex.Message);
        }
    }

    // ------------------------------------------------------------------------
    // Gear menu: Maintenance + Advanced sections. Verify and Repair used to
    // be sidebar buttons; now they live here under "Mantenimiento". Logs
    // is new — under "Avanzado".
    // ------------------------------------------------------------------------

    /// <summary>
    /// Gear-menu "Install another copy…": installs an ADDITIONAL isolated copy of
    /// the active mod into a new folder (a second install the launcher tracks and
    /// can switch between), instead of overwriting the existing one.
    /// </summary>
    private async void MenuInstallAnotherCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        if (_updateService.Profile.IsStockGame) return;
        await InstallAsync(addNewSlot: true);
    }

    private async void MenuRepairInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        // Stock Age of Empires III is detect-only — there is no launcher-managed
        // payload to repair. Never run a repair against the base game.
        if (_updateService.Profile.IsStockGame) return;
        if (!_modIsInstalled || string.IsNullOrEmpty(_updateService.InstallPath))
        {
            SetStatus(Strings.Get("StatusNotInstalled"));
            return;
        }
        await RepairInstallAsync();
    }

    private void MenuVerifyFiles_Click(object sender, RoutedEventArgs e)
    {
        // No launcher-managed install to verify for the stock base game.
        if (_updateService.Profile.IsStockGame) return;
        VerifyButton_Click(sender, e);
    }

    /// <summary>
    /// Opens the diagnostic log file in the system's default text editor —
    /// useful for support / debugging without us having to surface every
    /// internal state in the UI.
    /// </summary>
    private void MenuViewLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var logPath = AppPaths.LogFile;
            if (!File.Exists(logPath)) return;
            Services.HarnessMode.Start(new ProcessStartInfo
            {
                FileName = logPath,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Failed to open log: {ex.Message}");
        }
    }

    /// <summary>
    /// Bundles the diagnostic files into a single .zip, ASKING the user where to
    /// save it (a Save dialog pre-filled with a timestamped name + Desktop), then
    /// opens Explorer with it pre-selected — so a user reporting a bug can attach
    /// ONE file instead of hunting for the log under %LocalAppData%. The bundle
    /// excludes the config (Discord token) — see <see cref="DiagnosticLog.ExportBundle"/>.
    ///
    /// <para>Nothing in it blocks the UI thread any more, so the window stays usable — and
    /// clickable — while the bundle is built; <see cref="_sharingDiagnostics"/> is what stops a
    /// second click from starting a second export on top of the first.</para>
    /// </summary>
    private async Task ShareDiagnosticsAsync()
    {
        if (_sharingDiagnostics) return;
        _sharingDiagnostics = true;
        try { await ShareDiagnosticsCoreAsync(); }
        finally { _sharingDiagnostics = false; }
    }

    /// <summary>Set while <see cref="ShareDiagnosticsAsync"/> runs, Save dialog included.</summary>
    private bool _sharingDiagnostics;

    private async Task ShareDiagnosticsCoreAsync()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(desktop)) desktop = AppPaths.DataDir;

        var picker = new Microsoft.Win32.SaveFileDialog
        {
            Title = Strings.Get("ModPropShareDiagnosticsSaveTitle"),
            Filter = "ZIP archive (*.zip)|*.zip",
            DefaultExt = ".zip",
            FileName = $"WoL-diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
            InitialDirectory = desktop,
        };

        // Owner = the Properties dialog if it's open (so the Save box doesn't sit
        // behind it), else the main window.
        Window owner = _modPropertiesDialog ?? (Window)this;
        if (picker.ShowDialog(owner) != true) return;   // user cancelled — do nothing
        var zipPath = picker.FileName;

        try
        {
            // Integrity summary of the ACTIVE install, written next to the logs so
            // ExportBundle's *snapshot* glob stages it. This is what makes a report
            // closable without asking the user to run commands by hand: it records
            // whether a manifest-tracked file is simply GONE (the Defender
            // false-positive class) and whether the live stringtabley.xml still
            // matches the _originals snapshot version detection hashes. Best-effort
            // — a diagnostics extra must never block the export it feeds.
            await TryWriteInstallSnapshotAsync();

            // Also fold in the active mod's game user-data OOS/sync/log artifacts
            // (My Games\<folder>), so an in-game OUT-OF-SYNC report is diagnosable —
            // a sim desync is written by AoE3, not the launcher log. Read-only; null
            // (e.g. the stock game, which has no managed user-data folder) is a no-op.
            var gameUserDataDir = UserDataService.GetUserDataFolder(
                UserDataService.ResolveFolderName(_updateService.Profile, _config));
            // Off the UI thread. The bundle now describes the newest recordings, which means
            // inflating up to ten multi-megabyte files — seconds of work, and the window is on
            // screen while it happens. ExportBundle is fully synchronous, so this is a plain
            // hand-off; it is simply not the UI thread's work to do.
            var userData = gameUserDataDir;
            await Task.Run(() => DiagnosticLog.ExportBundle(zipPath, gameUserDataDir: userData));

            // Reveal the freshly-created zip selected in Explorer (ready to drag
            // into Discord / attach). /select expects a quoted absolute path.
            Services.HarnessMode.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{zipPath}\"",
                UseShellExecute = true,
            });
            DiagnosticLog.Write($"Diagnostics bundle written to '{zipPath}'.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Share diagnostics failed: {ex.Message}");
            ThemedConfirmDialog.Notice(owner,
                Strings.Get("ModPropShareDiagnostics"),
                Strings.Format("ModPropShareDiagnosticsFailed", ex.Message),
                ConfirmTone.Caution);
        }
    }

    /// <summary>
    /// Write <see cref="InstallSnapshot.FileName"/> into the data dir so the next
    /// <see cref="DiagnosticLog.ExportBundle"/> stages it. AWAITED, never blocked on: the
    /// export that follows needs the file on disk, and awaiting gives it that without
    /// holding the UI thread. Measured ~2 s on a real WoL install (3 key-file MD5s +
    /// ~43 000 existence probes), longer on a slow disk. It used to block
    /// (<c>.GetAwaiter().GetResult()</c>, "acceptable for an explicit user action"), which
    /// froze the window for those seconds every time a player did what support asks of them
    /// — usually because the launcher was already freezing.
    ///
    /// <para>The Task.Run stays: <see cref="InstallSnapshot.BuildAsync"/> does its hashing
    /// and probing synchronously between awaits, and on the UI thread every one of those
    /// stretches would freeze the window just the same. The state it needs is read here,
    /// on the UI thread, before the hand-off; the file is written inside it.</para>
    ///
    /// Swallows everything: a diagnostics extra must never be why a bundle fails.
    /// </summary>
    private async Task TryWriteInstallSnapshotAsync()
    {
        try
        {
            var installPath = _updateService.InstallPath;
            if (string.IsNullOrWhiteSpace(installPath)) return;

            var st = _config.GetState(_updateService.Profile.Id);
            var modId = _updateService.Profile.Id;
            var txId = st.ActiveTranslationId;
            var txVer = st.ActiveTranslationVersion;
            var txHash = st.ActiveTranslationContentHash;
            var txSource = st.ActiveTranslationSource;
            var target = Path.Combine(AppPaths.DataDir, InstallSnapshot.FileName);

            await Task.Run(async () =>
            {
                var text = await InstallSnapshot.BuildAsync(
                    modId, installPath, txId, txVer, default, txHash, txSource);
                File.WriteAllText(target, text);
            });
            DiagnosticLog.Write($"Install snapshot written for bundle ('{modId}').");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Install snapshot failed (non-fatal): {ex.Message}");
        }
    }

    // ------------------------------------------------------------------------
    // Progress panel "tone" (colour theme per operation type). The compact
    // sidebar panel keeps its layout but swaps borders + accents based on
    // what's running.
    // ------------------------------------------------------------------------

    private enum ProgressOperation
    {
        Install, Update, Repair, Verify, Uninstall, Generic,
    }

    private record ProgressTone(
        string Background,
        string Border,
        string Accent,
        string Icon);

    private static ProgressTone ToneFor(ProgressOperation op) => op switch
    {
        ProgressOperation.Install   => new("#1a2a3a", "#3a8cd9", "#5b9bd5", "⬇"),
        ProgressOperation.Update    => new("#1a2a3a", "#3a8cd9", "#5b9bd5", "↻"),
        ProgressOperation.Repair    => new("#3a2a1a", "#d4a04a", "#d4a04a", "🔧"),
        ProgressOperation.Verify    => new("#2a1a3a", "#a060d4", "#a060d4", "✓"),
        ProgressOperation.Uninstall => new("#3a1a1a", "#c84a4a", "#e63950", "✕"),
        _                           => new("#1a2a3a", "#3a8cd9", "#5b9bd5", "↻"),
    };

    private void SetProgressTone(ProgressOperation op)
    {
        var tone = ToneFor(op);
        ProgressPanelControl.OuterBorder.Background = SafeBrush(tone.Background, "#1a2a3a");
        ProgressPanelControl.OuterBorder.BorderBrush = SafeBrush(tone.Border, "#3a8cd9");
        ProgressPanelControl.ProgressPanelLabel.Foreground = SafeBrush(tone.Accent, "#5b9bd5");
        ProgressPanelControl.PatchProgress.Foreground = SafeBrush(tone.Accent, "#5b9bd5");
        ProgressPanelControl.OverallProgress.Foreground = SafeBrush(tone.Accent, "#5b9bd5");
        ProgressPanelControl.ProgressIcon.Text = tone.Icon;
        ProgressPanelControl.ProgressIcon.Foreground = SafeBrush(tone.Accent, "#5b9bd5");
    }

    // ------------------------------------------------------------------------
    // Game process detection
    // ------------------------------------------------------------------------

    /// <summary>
    /// Checks if the AoE3 game is currently running. If so, offers to close it.
    /// Returns true if it's safe to proceed (game not running, or user closed it).
    /// </summary>
    private bool EnsureGameNotRunning()
    {
        // A test run never closes a game: the one on this machine belongs to somebody else, and
        // this check goes by name. Anything the run may write lives in its own sandbox.
        if (Services.HarnessMode.Active) return true;

        var processes = Process.GetProcessesByName(GameProcessName());
        if (processes.Length == 0) return true;

        var result = ThemedConfirmDialog.AskThreeWay(this,
            Strings.Get("DlgGameRunningTitle"),
            Strings.Get("DlgGameRunningBody"),
            Strings.Get("DlgGameRunningClose"),
            Strings.Get("BtnCancel"),
            Strings.Get("DlgGameRunningKeep"),
            ConfirmTone.Caution);

        if (result == ConfirmAnswer.Confirm)
        {
            // The user consented to closing it, so the monitor's exit must not be reported
            // as the game having crashed on its own.
            _stopRequestedByUser = true;

            // Honour a kill that DIDN'T work. A game launched elevated (the compat-layer case
            // this whole area exists for) can't be killed by an un-elevated launcher, and
            // returning "go ahead" anyway sends the installer on to overwrite files the running
            // game still holds open. Better to say plainly that it is still running.
            bool allClosed = true;
            foreach (var p in processes)
            {
                if (!Services.GameProcessCloser.Stop(p, reason: "the user agreed to close it before an install"))
                    allClosed = false;
                p.Dispose();
            }
            if (!allClosed)
            {
                DiagnosticLog.Write("EnsureGameNotRunning: the game could not be closed — refusing to continue.");
                SetStatus(Strings.Get("StatusGameStillRunning"));
            }
            return allClosed;
        }

        foreach (var p in processes) p.Dispose();
        return result != ConfirmAnswer.Cancel;
    }

    // ------------------------------------------------------------------------
    // Install verification
    // ------------------------------------------------------------------------

    /// <summary>
    /// How Verify and Repair diagnose <paramref name="profile"/>'s install: covered files through the
    /// snapshot only while a translation is applied (see <see cref="DiagnoseOptions"/>).
    /// </summary>
    private DiagnoseOptions DiagnoseOptionsFor(ModProfile profile)
    {
        var active = _config.Mods.TryGetValue(profile.Id, out var st) ? st.ActiveTranslationId : null;
        return new DiagnoseOptions(HashPass: true, TranslationActive: !string.IsNullOrEmpty(active));
    }

    /// <summary>
    /// Restores <paramref name="damaged"/> engine files of an isolated clone from the player's own
    /// AoE3, or returns null when this install is not eligible (see EngineRestore.Eligibility).
    /// Runs off the UI thread; config values are passed in rather than read here.
    /// </summary>
    private static IReadOnlyList<Services.Repair.EngineRestoreItem>? RestoreEngineFiles(
        string installPath, ModProfile profile, InstallManifest manifest, IReadOnlyList<string> damaged,
        string? manualRoot, IReadOnlyList<string> registeredInstalls, CancellationToken ct)
    {
        var roots = CleanAoe3Roots(manifest.Aoe3SourcePath, manualRoot);
        var refusal = Services.Repair.EngineRestore.Eligibility(profile, installPath, manifest, roots);
        if (refusal != Services.Repair.EngineRestoreRefusal.None)
        {
            DiagnosticLog.Write($"Engine restore not attempted for '{profile.Id}': {refusal}.");
            return null;
        }

        var sources = new List<string>();
        foreach (var candidate in new[] { manifest.Aoe3SourcePath, manualRoot }.Concat(roots))
            if (!string.IsNullOrWhiteSpace(candidate)
                && !sources.Contains(candidate!, StringComparer.OrdinalIgnoreCase))
                sources.Add(candidate!);

        var addonOwned = AddonOwnership.Load(installPath).Values.SelectMany(v => v);
        var never = Services.Repair.EngineRestore.NeverRestore(profile, manifest, addonOwned);
        var backupRoot = Path.Combine(AppPaths.DataDir, "engine-backup",
            Services.OperationJournal.KeyFor(installPath), DateTime.Now.ToString("yyyyMMdd-HHmmss"));

        var items = Services.Repair.EngineRestore.Restore(
            installPath, manifest, damaged, never, sources, registeredInstalls, backupRoot, ct);
        foreach (var item in items)
            DiagnosticLog.Write($"Engine restore: {item.Path} -> {item.Result}" +
                                (item.Source != null ? $" (source '{item.Source}')" : ""));
        return items;
    }

    /// <summary>
    /// After leaving a test version: the base-game files it covered and the version just laid does not bring
    /// (<see cref="Services.Repair.BaseFilesRestore"/>). Best effort: the update is done and stands either way.
    /// </summary>
    /// <returns>How many could not be put back.</returns>
    private static int RestoreBaseFiles(string installPath, ModProfile profile, InstallManifest before,
        string? manualRoot, IReadOnlyList<string> registeredInstalls)
    {
        try
        {
            var after = InstallManifest.TryLoad(installPath);
            if (after == null) return 0;
            var never = Services.Repair.EngineRestore.NeverRestore(profile, after, AddonOwnership.Load(installPath).Values.SelectMany(v => v));
            var roots = CleanAoe3Roots(before.Aoe3SourcePath, manualRoot);
            var refusal = Services.Repair.BaseFilesRestore.Eligibility(profile, installPath, after, roots);
            if (refusal != Services.Repair.EngineRestoreRefusal.None)
            {
                DiagnosticLog.Write($"Base files of a test version not put back for '{profile.Id}': {refusal}.");
                return Services.Repair.BaseFilesRestore.Candidates(before, after, never)
                    .Count(f => before.OverlayFiles.Any(o => string.Equals(o.Replace('\\', '/'), f, StringComparison.OrdinalIgnoreCase)));
            }
            var sources = new[] { before.Aoe3SourcePath, manualRoot }.Concat(roots)
                .Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var backupRoot = Path.Combine(AppPaths.DataDir, "engine-backup",
                Services.OperationJournal.KeyFor(installPath), DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            var items = Services.Repair.BaseFilesRestore.Restore(installPath, before, after, never, sources, registeredInstalls, backupRoot);
            foreach (var item in items)
                DiagnosticLog.Write($"Base file of a test version: {item.Path} -> {item.Result}");
            if (items.Any(i => i.Result is Services.Repair.EngineRestoreResult.Restored or Services.Repair.EngineRestoreResult.AlreadyGood)) after.Save();
            return Services.Repair.BaseFilesRestore.Left(items);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Base files of a test version: {ex.Message}");
            return 0;
        }
    }

    /// <summary>
    /// Moves <paramref name="leftovers"/> out of an isolated clone into a backup, or returns null
    /// when this install is not eligible (see LeftoverCleanup.Eligibility). Re-selects on disk so
    /// only what the install's own rules pick is ever moved, whatever the caller passed.
    /// </summary>
    private static IReadOnlyList<Services.Repair.LeftoverItem>? RemoveLeftovers(
        string installPath, ModProfile profile, InstallManifest manifest, IReadOnlyList<string> leftovers,
        string? manualRoot, CancellationToken ct)
    {
        var roots = CleanAoe3Roots(manifest.Aoe3SourcePath, manualRoot);
        var refusal = Services.Repair.LeftoverCleanup.Eligibility(profile, installPath, manifest, roots);
        if (refusal != Services.Repair.LeftoverRefusal.None)
        {
            DiagnosticLog.Write($"Leftover cleanup not attempted for '{profile.Id}': {refusal}.");
            return null;
        }

        var owned = AddonOwnership.Load(installPath).Values.SelectMany(v => v);
        var allowed = Services.Repair.LeftoverCleanup.Select(profile, manifest, owned,
                rel => File.Exists(Path.Combine(installPath, rel.Replace('/', Path.DirectorySeparatorChar))))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = leftovers.Where(allowed.Contains).ToList();
        if (selected.Count == 0) return Array.Empty<Services.Repair.LeftoverItem>();

        var backupRoot = Path.Combine(AppPaths.DataDir, "leftover-backup",
            Services.OperationJournal.KeyFor(installPath), DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var items = Services.Repair.LeftoverCleanup.Remove(installPath, selected, backupRoot, ct);
        // Named, not counted: the files are gone from the install afterwards.
        foreach (var item in items)
            DiagnosticLog.Write($"Leftover cleanup: {item.Path} -> " +
                                (item.Removed ? $"moved to '{backupRoot}'" : $"kept ({item.Error})"));
        return items;
    }

    /// <summary>
    /// Every real, clean AoE3 folder on this machine (the clone source, the manual pin, and what
    /// detection finds), both the game folder and its parent. A launcher clone or any mod folder is
    /// excluded by <see cref="AoE3Detector.IsCleanAoE3Folder"/>.
    /// </summary>
    private static IReadOnlyList<string> CleanAoe3Roots(string? cloneSource, string? manualRoot)
    {
        var roots = new List<string>();
        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            var trimmed = dir.TrimEnd('\\', '/');
            if (!roots.Contains(trimmed, StringComparer.OrdinalIgnoreCase)) roots.Add(trimmed);
        }
        if (!string.IsNullOrWhiteSpace(cloneSource) && AoE3Detector.IsCleanAoE3Folder(cloneSource)) Add(cloneSource);
        if (!string.IsNullOrWhiteSpace(manualRoot) && AoE3Detector.IsCleanAoE3Folder(manualRoot)) Add(manualRoot);
        try
        {
            foreach (var inst in AoE3Detector.FindAll())
            {
                if (!AoE3Detector.IsCleanAoE3Folder(inst.ModRoot) && !AoE3Detector.IsCleanAoE3Folder(inst.GameFolder))
                    continue;
                Add(inst.ModRoot);
                Add(inst.GameFolder);
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Engine restore: AoE3 detection failed: {ex.Message}");
        }
        return roots;
    }

    /// <summary>
    /// The one place a Verify result becomes something to ACT on: Repair right there, or copy the
    /// full list (the status line shows ten, the log has the rest — neither is where a player
    /// asking for help on Discord can reach it). Repair is refused if the displayed mod changed
    /// since, so the button can never repair a mod the list was not about.
    /// </summary>
    private void ShowVerifyResultToast(string modId, int count, string where, IReadOnlyList<string> lines)
    {
        var list = string.Join(Environment.NewLine, lines);
        ShowAppToast(new Controls.AppToast.ToastOptions(
            Tone: Controls.AppToast.ToastTone.Warn,
            Icon: Controls.AppToast.ToastIcon.Warn,
            Title: count == 1 ? Strings.Get("ToastVerifyProblemsOne") : Strings.Format("ToastVerifyProblemsTitle", count),
            Body: where,
            Actions: new[]
            {
                new Controls.AppToast.ToastAction(Strings.Get("ToastActionRepairNow"), Controls.AppToast.ToastButton.Action, () =>
                {
                    if (_isBusy || !string.Equals(_updateService.Profile.Id, modId, StringComparison.OrdinalIgnoreCase))
                        return;
                    _ = RepairInstallAsync();
                }),
                new Controls.AppToast.ToastAction(Strings.Get("ToastActionCopyList"), Controls.AppToast.ToastButton.Solid, () =>
                {
                    try
                    {
                        Clipboard.SetText(list);
                        SetStatus(Strings.Format("StatusVerifyListCopied", count));
                    }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Write($"Copying the verify list failed: {ex.Message}");
                    }
                },
                // Copying is not the card's answer: closing it took the Repair button away.
                KeepOpen: true, DoneLabel: Strings.Get("ToastActionCopied")),
            },
            AutoDismissMs: 20000,
            // The answer to the Verify the player just ran.
            Cause: Services.ToastCause.Answer,
            ModId: modId));
    }

    /// <summary>
    /// Before a PLAIN repair downloads the whole mod to fix a handful of files: say what it costs
    /// and let the player decide. The payload is published as one archive, so there is no smaller
    /// download to offer — but "Repair" turning one damaged file into five gigabytes, silently, is
    /// the surprise this prevents. Only for large payloads of known size; below that, or unknown,
    /// the repair just runs as before.
    /// </summary>
    private bool ConfirmRepairCost(int damagedFiles, long payloadBytes)
    {
        if (payloadBytes < LargeRepairDownloadBytes) return true;
        bool yes = ThemedConfirmDialog.Ask(this,
            Strings.Get("DlgRepairCostTitle"),
            Strings.Format("DlgRepairCostBody", damagedFiles, FormatBytes(payloadBytes)),
            Strings.Get("DlgRepairCostConfirm"),
            Strings.Get("BtnCancel"));
        DiagnosticLog.Write(
            $"Repair cost prompt ({damagedFiles} file(s), {FormatBytes(payloadBytes)}): {(yes ? "Yes" : "No")}.");
        return yes;
    }

    /// <summary>
    /// Whether Repair may restore single files instead of re-laying the whole mod
    /// (<see cref="Services.Repair.GranularRestore"/>). One predicate for the repair that acts on
    /// it and for the Verify text that describes what Repair will do, so the two cannot disagree.
    /// </summary>
    /// <para>2026-11-18: the player's "Download only what changed" (on by default), no longer
    /// developer mode — <see cref="Services.Repair.IncrementalDownloads"/> is the rule.</para>
    private bool GranularRestoreEnabled => Services.Repair.IncrementalDownloads.MayRestoreFiles(_config.DeltaDownloadsOnly);

    /// <summary>A download big enough to ask about first (see <see cref="ConfirmRepairCost"/>).</summary>
    private const long LargeRepairDownloadBytes = 512L * 1024 * 1024;

    /// <summary>
    /// The sentence for a verdict Repair cannot fix by re-laying the payload, or null when a re-lay
    /// is the answer. Engine damage is worded by install type: an isolated install's engine is the
    /// mod's own copy of the game, an in-place one is the player's.
    /// </summary>
    private static string? IntegrityMessage(IntegrityReport report, ModProfile profile)
        => IntegrityVerdict(report, profile) is { } v ? Strings.Format(v.Key, v.Count) : null;

    /// <summary>The same verdict on the notice, whose title has the count: where the files are and what
    /// to do, in two lines.</summary>
    internal static string IntegrityCardText(IntegrityReport report, ModProfile profile)
        => IntegrityVerdict(report, profile)?.Key switch
        {
            "VerifyBlockedBody" => Strings.Get("ToastVerifyBlocked"),
            "VerifyInUseBody" => Strings.Get("ToastVerifyInUse"),
            "VerifyLeftoverBody" => Strings.Get("ToastVerifyLeftover"),
            "VerifyEngineIsolatedBody" => Strings.Format("ToastVerifyEngineIsolated", profile.DisplayName),
            "VerifyEngineInPlaceBody" => Strings.Get("ToastVerifyEngineInPlace"),
            _ => Strings.Format("ToastVerifyMod", profile.DisplayName),
        };

    private static (string Key, int Count)? IntegrityVerdict(IntegrityReport report, ModProfile profile)
    {
        var route = IntegrityService.Route(report);
        if (route == RepairRoute.Antivirus)
            return ("VerifyBlockedBody", report.CountOf(IntegrityKind.Blocked));
        if (route == RepairRoute.InUse)
            return ("VerifyInUseBody", report.CountOf(IntegrityKind.Unreadable));

        int engine = report.CountOf(IntegrityKind.Engine);
        bool overlay = report.CountOf(IntegrityKind.Missing, IntegrityKind.Damaged, IntegrityKind.Structural) > 0;
        if (overlay) return null;
        if (engine == 0)
        {
            int leftover = report.CountOf(IntegrityKind.Leftover);
            return leftover > 0 ? ("VerifyLeftoverBody", leftover) : null;
        }
        return (profile.InstallType == ModInstallType.IsolatedFolder
            ? "VerifyEngineIsolatedBody" : "VerifyEngineInPlaceBody", engine);
    }

    /// <summary>
    /// Output of <see cref="ResolvePayloadUrlsAsync"/>. <see cref="Sha256"/>
    /// is a parallel array to <see cref="Urls"/> (same length) when any
    /// hash is pinned; null when no hashes are available for this
    /// mechanism. Individual array slots may be empty strings if only
    /// some parts have a pin. <see cref="NativeInstallService"/>
    /// skips verification for empty slots, so passing this through
    /// is safe even for legacy paths that don't ship hashes.
    /// </summary>
    private record PayloadResolution(string[] Urls, string[]? Sha256, string? Version = null, long TotalBytes = -1);

    /// <summary>
    /// Resolves the download URLs for the active mod's install/repair payload.
    /// Shared by <see cref="InstallAsync"/> and <see cref="RepairInstallAsync"/>
    /// so both flows handle every mechanism identically.
    ///
    /// On failure the helper sets a user-facing status and returns null —
    /// callers should bail (no return-bool noise needed).
    /// </summary>
    private async Task<PayloadResolution?> ResolvePayloadUrlsAsync(
        UpdateService? targetService = null, string? overrideTag = null)
    {
        var service = targetService ?? _updateService;
        var profile = service.Profile;
        if (profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases)
        {
            var ghs = profile.GitHubReleases;
            if (ghs == null
                || string.IsNullOrEmpty(ghs.SourceRepo)
                || string.IsNullOrEmpty(ghs.ApprovedReleaseTag))
            {
                SetStatus(Strings.Get("DlgInstallNoUrlBody"));
                return null;
            }
            try
            {
                // overrideTag (when set) installs a user-chosen version. Null =
                // the default target: the approved tag, or — for follow-latest
                // mods — the newest stable release cached by CheckAsync
                // (EffectiveGitHubTag; external-hosted mods always resolve to
                // approved there, so ResolveAssetAsync's external guard holds).
                var tag = string.IsNullOrWhiteSpace(overrideTag)
                    ? EffectiveGitHubTag(profile)
                    : overrideTag;
                var payload = await new GitHubReleaseDownloader()
                    .ResolveAssetAsync(ghs, tag, default, profile.UserDataPayload);
                // External-hosting path carries a SHA-256 pin (required by
                // ResolveAssetAsync itself) and is single-url by construction.
                // A GitHub asset carries GitHub's own digest when the release publishes one
                // (integrity, 2026-11-18), and may resolve to several ordered parts when the
                // payload is too big for one GitHub asset.
                return new PayloadResolution(
                    payload.Urls.ToArray(), payload.ExpectedSha256?.ToArray(), TotalBytes: payload.Size);
            }
            catch (Exception ex)
            {
                SetStatus($"Error: {ex.Message}");
                DiagnosticLog.Write($"GitHubReleases asset resolution failed: {ex}");
                return null;
            }
        }

        // Non-GitHubReleases path: WoL multipart URLs from the profile (or the user's own
        // config override), or LauncherConfig.InstallerZipUrl as a last resort. The
        // profile's SHA-256 pins travel only with the profile's OWN urls — a catalog payload
        // is never accepted without them (ModRegistry.TryAcceptPayloadOverride) — and never
        // with a mirror the user configured, whose bytes they do not describe.
        var payloadUrls = service.EffectivePayloadZipUrls();
        if (payloadUrls != null && payloadUrls.Length > 0)
        {
            var wol = profile.Wol;
            bool ownUrls = wol != null && ReferenceEquals(payloadUrls, wol.PayloadZipUrls);
            var pins = ownUrls && wol!.PayloadSha256.Length == payloadUrls.Length
                ? wol.PayloadSha256
                : null;
            // The version travels under the same rule as the pins: it describes the profile's own
            // payload, never a mirror the user configured.
            var version = ownUrls && !string.IsNullOrWhiteSpace(wol!.PayloadVersion)
                ? wol.PayloadVersion.Trim()
                : null;
            if (profile.UpdateMechanism == ModUpdateMechanism.WolPatcher && version == null)
                DiagnosticLog.Write(
                    $"Payload version for '{profile.Id}' is unknown ({(ownUrls ? "not declared" : "user mirror")}); " +
                    "the install will be stamped with the detected/latest version as before.");
            return new PayloadResolution(payloadUrls, pins, version);
        }

        if (profile.AcceptsGlobalPayloadOverride && !string.IsNullOrWhiteSpace(_config.InstallerZipUrl))
            return new PayloadResolution(new[] { _config.InstallerZipUrl }, null);

        SetStatus(Strings.Get("DlgInstallNoUrlBody"));
        return null;
    }

    /// <summary>
    /// The SYNCHRONOUS half of <see cref="ResolvePayloadUrlsAsync"/>: can this mod be installed at
    /// all? Sets the same user-facing status and returns false for a mod with no configured source
    /// (<c>DelegatedExternal</c>, <c>Manual</c>, or a misconfigured <c>github</c> block).
    ///
    /// <para>It exists so <see cref="RepairInstallAsync"/> can keep that guard while DEFERRING the
    /// network call that resolves the actual asset. Resolving eagerly used to abort the whole run
    /// before the patch path was ever reached, which made a release carrying only patches — the
    /// entire point of the chain — unreachable.</para>
    /// </summary>
    private bool CanResolvePayload(UpdateService? targetService = null)
    {
        var service = targetService ?? _updateService;
        var profile = service.Profile;

        if (profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases)
        {
            var ghs = profile.GitHubReleases;
            if (ghs != null
                && !string.IsNullOrEmpty(ghs.SourceRepo)
                && !string.IsNullOrEmpty(ghs.ApprovedReleaseTag))
                return true;
        }
        else
        {
            var payloadUrls = service.EffectivePayloadZipUrls();
            if (payloadUrls != null && payloadUrls.Length > 0) return true;
            if (profile.AcceptsGlobalPayloadOverride && !string.IsNullOrWhiteSpace(_config.InstallerZipUrl)) return true;
        }

        SetStatus(Strings.Get("DlgInstallNoUrlBody"));
        return false;
    }

    /// <summary>
    /// Picks the right version string to stamp into the install manifest /
    /// registry based on the active profile's update mechanism. Shared by
    /// <see cref="InstallAsync"/> and <see cref="RepairInstallAsync"/>.
    /// </summary>
    private string ResolveInstallVersion(UpdateService? targetService = null, string? overrideTag = null)
    {
        var service = targetService ?? _updateService;
        var profile = service.Profile;
        return profile.UpdateMechanism switch
        {
            // overrideTag stamps the user-chosen version; else the effective
            // default (approved tag, or the cached latest for follow-latest
            // mods) — this MUST match what ResolvePayloadUrlsAsync downloads.
            ModUpdateMechanism.GitHubReleases =>
                string.IsNullOrWhiteSpace(overrideTag)
                    ? EffectiveGitHubTag(profile)
                    : overrideTag.Trim(),
            _ => service.CurrentVersion?.Ver
                ?? service.LatestVersion?.Ver ?? "",
        };
    }

    /// <summary>
    /// The GitHub tag a default (no explicit user choice) install/update of
    /// this mod targets. Delegates to the pure
    /// <see cref="UpdateService.ResolveEffectiveGitHubTag"/> with the cached
    /// latest tag CheckAsync persisted — fresh by construction: the Update CTA
    /// only appears after a CheckAsync, which is what writes the cache.
    /// IMPORTANT: never thread this value through
    /// <c>targetReleaseTag</c>/<c>overrideTag</c> — those mean "the USER chose
    /// a version" and trigger the version-picker auto-pin, which would pin the
    /// mod and suppress every future follow-latest update.
    /// </summary>
    private string EffectiveGitHubTag(ModProfile profile)
        => _installingNewCopy
            ? UpdateService.RecommendedTag(profile, _config.GetState(profile.Id))
            : UpdateService.EffectiveTag(profile, _config.GetState(profile.Id));

    /// <summary>Another copy starts on the recommended version: "receive test versions" is of the copy that
    /// turned it on.</summary>
    private bool _installingNewCopy;

    /// <summary>
    /// Asked before going from a test version to the stable one with the test versions on: go, or stay and not
    /// be asked again until something else comes out. False = nothing to install now.
    /// </summary>
    private bool MayLeaveTestVersion()
    {
        var profile = _updateService.Profile;
        var state = _config.GetState(profile.Id);
        var installed = state.LastKnownVersion;
        var target = EffectiveGitHubTag(profile);
        if (!TestChannel.On(profile, state) || !TestChannel.Leaves(state, installed, target)) return true;
        var answer = ThemedConfirmDialog.AskThreeWay(this, Strings.Get("DlgTestVersionLeaveTitle"),
            Strings.Format("DlgTestVersionLeaveBody", target, installed),
            Strings.Format("DlgTestVersionGoTo", target), Strings.Get("DlgNotNow"), Strings.Format("DlgTestVersionStay", installed));
        if (answer != ConfirmAnswer.Left) return answer == ConfirmAnswer.Confirm;
        state.DeclinedStableVersion = target;
        _config.Save();
        DiagnosticLog.Write($"Test versions of '{profile.Id}': staying on '{installed}', '{target}' not offered again.");
        if (_checkResultCache.TryGetValue(profile.Id, out var last)) ApplyCheckResult(last);
        return false;
    }

    /// <summary>
    /// Fase 1 — enumerate the active GitHubReleases mod's published versions so
    /// the Mod Properties picker can list them. Empty for non-GitHubReleases mods
    /// or when no source repo is configured. Network errors propagate so the
    /// dialog can show a "couldn't load versions" hint.
    /// </summary>
    private async Task<IReadOnlyList<GitHubReleaseDownloader.ReleaseInfo>> ListGitHubVersionsAsync()
    {
        var ghs = _updateService.Profile.GitHubReleases;
        if (_updateService.Profile.UpdateMechanism != ModUpdateMechanism.GitHubReleases
            || ghs == null || string.IsNullOrWhiteSpace(ghs.SourceRepo))
            return Array.Empty<GitHubReleaseDownloader.ReleaseInfo>();
        return await new GitHubReleaseDownloader().ListReleasesAsync(ghs.SourceRepo);
    }

    /// <summary>
    /// Fase 1 — install a user-chosen GitHubReleases version (re-overlay the
    /// chosen tag's payload via the shared repair/update path). Routes through
    /// <see cref="RepairInstallAsync"/> with the target tag so download +
    /// verify + manifest-stamp + the auto-pin all run exactly like a normal
    /// update, just for a specific version.
    /// </summary>
    private Task InstallGitHubVersionAsync(string tag) =>
        RepairInstallAsync(asUpdate: true, targetReleaseTag: tag);

    /// <summary>
    /// The detected AoE3 folder that <paramref name="destination"/> would install ON TOP
    /// of, or null when the destination is safe.
    ///
    /// <para>Refuses the game's own folders, NOT a subfolder beside them: putting a mod in
    /// <c>…\Age Of Empires 3\Wars of Liberty</c> is the normal convention and must keep
    /// working. The one nested case that IS refused is anything under a Steam-style
    /// <c>bin\</c> (where <c>GameFolder != ModRoot</c>) — that's inside the game itself. On
    /// a flat layout the two are the same folder, so only an exact match is refused or the
    /// convention above would be rejected too.</para>
    /// </summary>
    private static string? FindAoe3FolderConflict(string destination)
    {
        if (string.IsNullOrWhiteSpace(destination)) return null;

        static string Norm(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\', '/'); }
            catch { return p.TrimEnd('\\', '/'); }
        }
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static bool Inside(string child, string parent) =>
            child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        var dest = Norm(destination);

        foreach (var install in AoE3Detector.FindAll())
        {
            var root = string.IsNullOrEmpty(install.ModRoot) ? null : Norm(install.ModRoot);
            var game = string.IsNullOrEmpty(install.GameFolder) ? null : Norm(install.GameFolder);

            if (root != null && Same(dest, root)) return root;
            if (game != null && Same(dest, game)) return game;

            // Inside the executables folder of a split (Steam) layout.
            if (game != null && root != null && !Same(game, root) && Inside(dest, game)) return game;
        }

        return null;
    }

    /// <summary>
    /// Full first-time install flow (native — no Inno Setup):
    ///   1. Shows a styled dialog to pick destination folder
    ///   2. Downloads the mod's payload (multipart for WoL, single asset for
    ///      GitHubReleases — see <see cref="ResolvePayloadUrlsAsync"/>)
    ///   3. Clones AoE3 to the destination (if detected)
    ///   4. Copies the mod's files on top
    ///   5. Creates shortcuts + registry entries
    ///   6. Verifies the installation
    /// </summary>
    /// <param name="targetService">
    /// Optional override so the Mod Browser (v0.9) can install a mod that
    /// isn't the currently active one without forcing a mod-switch first.
    /// When null we default to <see cref="_updateService"/>, which keeps
    /// every existing call site behaving exactly as before.
    /// </param>
    /// <param name="addNewSlot">
    /// When true, install an ADDITIONAL copy of an already-installed mod into a
    /// new folder instead of overwriting the existing one: suggests a
    /// collision-free folder, always clones (isolated copy, even for
    /// InPlaceOverlay mods), disambiguates shortcuts/registry per-install, and
    /// on completion rotates the previous active install into OtherInstalls.
    /// </param>
    private async Task InstallAsync(UpdateService? targetService = null, bool addNewSlot = false)
    {
        if (_isBusy) return;
        _installingNewCopy = addNewSlot;
        try { await InstallCoreAsync(targetService, addNewSlot); }
        finally { _installingNewCopy = false; }
    }

    private async Task InstallCoreAsync(UpdateService? targetService, bool addNewSlot)
    {

        // Check if game is running first
        if (!EnsureGameNotRunning()) return;

        // An install is a deliberate act: look at the disk afresh rather than reuse the few
        // seconds of cached detection the startup passes share.
        AoE3Detector.Invalidate();

        // Resolve once at the top so the rest of the body talks about the
        // install target uniformly via `profile` / `service`.
        var service = targetService ?? _updateService;
        var profile = service.Profile;

        // Tracks whether the install verified clean — gates the post-install
        // auto-continue-into-update ("todo corrido") below so it never fires
        // after a failed / incomplete install.
        bool installSucceeded = false;
        // True when an addNewSlot copy install left the CURRENT active install in place — the
        // new copy is registered inactive, so the tail must NOT auto-continue an update against
        // the still-active OTHER copy. keptCopyVersion is that new copy's snapshot version, for
        // the "Copy installed" bell (no CheckAsync runs on it, so CurrentVersion would be null).
        bool keptCurrentActive = false;
        string keptCopyVersion = "";
        // Install id of the freshly-registered copy, so the tail can (when safe) auto-switch to it
        // and bring it fully current — "install from scratch, then update" for a copy (Option A).
        string newCopyInstallId = "";

        var payload = await ResolvePayloadUrlsAsync(service);
        if (payload == null) return;
        var payloadUrls = payload.Urls;
        var payloadSha256 = payload.Sha256;

        // A mod that ships patch-only releases has no full .zip on its newest tag, so the fresh
        // install lands on the newest release that DOES carry one (the "baseline") and the tail
        // below chains from there. Best-effort: any doubt leaves the resolution above untouched
        // and the install proceeds exactly as it does for every other mod.
        var baselineVersionOverride = "";
        if (DeltaPatchService.IsEligible(service.Profile))
        {
            try
            {
                var ghs = service.Profile.GitHubReleases!;
                var graph = await new GitHubReleaseDownloader()
                    .ListReleaseGraphAsync(ghs.SourceRepo, _operatingCts?.Token ?? default);
                var plan = DeltaChainPlanner.Build(
                    graph, installedTag: null, EffectiveGitHubTag(service.Profile),
                    DeltaChainPlanner.BaselinePolicy.Any,
                    nonPayloadAsset: service.Profile.UserDataPayload);

                // Step 0 is necessarily a FullBaseline here (nothing is installed yet).
                var baseStep = plan?.Steps.FirstOrDefault();
                if (baseStep != null && baseStep.Kind == DeltaChainPlanner.StepKind.FullBaseline
                    && !string.IsNullOrWhiteSpace(baseStep.AssetUrl))
                {
                    // A split baseline expands to its ordered parts here; a single asset stays one url.
                    payloadUrls = DeltaChainPlanner.BaselineUrlsOf(baseStep).ToArray();
                    // GitHub's own digest per part when the release publishes one (integrity).
                    payloadSha256 = DeltaChainPlanner.BaselineDigestsOf(baseStep);
                    baselineVersionOverride = baseStep.ToTag;
                    if (plan!.PatchSteps.Count > 0)
                        DiagnosticLog.Write(
                            $"Fresh install of {service.Profile.Id}: baseline '{baseStep.ToTag}' " +
                            $"+ {plan.PatchSteps.Count} patch(es) to reach the latest.");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Baseline resolution failed (using the normal payload): {ex.Message}");
            }
        }

        // Detect AoE3
        var aoe3Installs = AoE3Detector.FindAll();

        // Fallback: if the fast name/registry detection found nothing, run a
        // bounded content scan that catches a clean AoE3 base in a NON-STANDARD
        // folder (e.g. …\Microsoft Studios\Age of Empires III) the probes miss.
        // Off the UI thread; the passive variant skips whole-drive enumeration
        // (an antivirus behavioural signal). Non-fatal — worst case is the same
        // "no AoE3 detected" the dialog already handles.
        if (aoe3Installs.Count == 0)
        {
            try
            {
                aoe3Installs = await Task.Run(
                    () => AoE3Detector.FindAllDeep(includeDriveRoots: false));
                if (aoe3Installs.Count > 0)
                    DiagnosticLog.Write(
                        $"Install: deep AoE3 scan found base at '{aoe3Installs[0].ModRoot}'.");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Install: deep AoE3 scan failed (non-fatal): {ex.Message}");
            }
        }

        // Last resort: the user already pinned their AoE3 base by hand (durable
        // config.Aoe3ManualPath — survives mod switches). Reuse it so a non-standard
        // install the scans can't locate isn't re-hunted for every mod install. Only
        // when nothing else was found, and only if it's a clean, cloneable AoE3 (the
        // helper rejects mod folders / anything without age3y.exe + data\).
        if (aoe3Installs.Count == 0)
        {
            var pinned = AoE3Detector.InstallationFromManualRoot(_config.Aoe3ManualPath);
            if (pinned != null)
            {
                aoe3Installs = new List<AoE3Detector.Installation> { pinned };
                DiagnosticLog.Write(
                    $"Install: reusing manually-pinned AoE3 base '{pinned.ModRoot}'.");
            }
        }

        // An IN-PLACE overlay adds its files to the AoE3 the user already has, so there is
        // nothing to clone: the base game is already at the destination. Routing it through
        // the mod-only install is what makes the manifest say `clonedAoe3: false`, which is
        // in turn what makes Uninstall remove only the mod's own files instead of the whole
        // folder. An ADDITIONAL copy (addNewSlot) is always an isolated clone even for these
        // mods — two overlays can't share one game folder.
        bool overlayInPlace = profile.InstallType == ModInstallType.InPlaceOverlay && !addNewSlot;

        string? aoe3SourcePath = null;
        string? aoe3SourceLabel = null;

        if (aoe3Installs.Count > 0)
        {
            // Use ModRoot (full AoE3 install root) as the clone source, NOT
            // GameFolder. For Steam, GameFolder is the `bin\` subfolder which
            // contains only the executable — cloning that would skip data\,
            // sound\, art\ and the rest of the game files the mod needs.
            aoe3SourcePath = aoe3Installs[0].ModRoot;
            aoe3SourceLabel = aoe3Installs[0].Source;
        }

        // Default destination depends on InstallType (InstallFolderSuggestion.Suggest):
        //   * an additional copy → a numbered, collision-free folder beside the AoE3 source;
        //   * InPlaceOverlay → the AoE3 folder the ENGINE reads: the one holding data\.
        //     FindAoe3InstallRoot derives it the same way the stock-game profile does
        //     (parent of bin\, else the exe's folder — whichever has data\), so on Steam
        //     it lands in …\Age Of Empires 3\bin and on a flat layout at the root. Getting
        //     this level wrong installs the mod one directory above everything AoE3 loads.
        //   * IsolatedFolder → last time's folder while its leaf still names THIS mod (raw or
        //     cleaned name, or the catalog's defaultFolder leaf) and it is still a valid path;
        //     else <detected AoE3 folder>\<clean name> — the same convention for every mod,
        //     beside the base game it clones.
        // With no AoE3 detected: the catalog's defaultFolder when it is a valid full path, else
        // Program Files (x86)\<clean name>. Never a relative path — two of the old fallbacks were
        // the bare display name, which resolved against the process's current folder.
        //
        // The CLEAN name (SafeFolderName) is what makes "Age of Empires 1: HD Edition" install at
        // all: the colon used to reach Directory.CreateDirectory only after the whole download.
        // Deliberately NOT using LauncherConfig.DefaultInstallFolder — that legacy setting is
        // WoL-specific and would leak the WoL path into unrelated mod installs.
        // The user can still override the suggested folder in the dialog.
        var modState = _config.GetState(profile.Id);
        string suggestedFolder = InstallFolderSuggestion.Suggest(
            new SuggestionInputs(
                profile, addNewSlot, aoe3SourcePath,
                InPlaceRoot: !addNewSlot && profile.InstallType == ModInstallType.InPlaceOverlay
                    ? GameLauncher.FindAoe3InstallRoot(_config)
                    : null,
                LastInstallPath: modState.InstallPath,
                RegisteredInstallPaths: modState.AllInstallPaths().ToList(),
                ProgramFilesX86: InstallFolderSuggestion.ProgramFilesX86()),
            Directory.Exists,
            InstallFolderRules.CurrentDriveRoots());

        // Record pre-existing saves/metropolises in Documents\My Games\<mod>, without
        // interrupting. This used to open a modal offering a backup; it was removed
        // because it barged in on every fresh install right after the user had already
        // decided to install. Backups stay available ON DEMAND (gear menu → Create
        // backup now, and Properties → USER DATA). The log line stays: it is the only
        // record that the user had prior data at install time, which is what a
        // diagnostic bundle needs when someone reports losing their saves.
        LogPreExistingUserData();

        // Show the styled install dialog (single popup, no MessageBoxes)
        // Design 74c: with no AoE3 yet, the mod's folder waits for it. The suggestion would be a
        // guess under Program Files, and the dialog fills the real one once the source is known.
        if (string.IsNullOrEmpty(aoe3SourcePath) && !overlayInPlace && !addNewSlot
            && !string.Equals(_config.GetState(profile.Id).InstallPath, suggestedFolder, StringComparison.OrdinalIgnoreCase))
            suggestedFolder = "";

        var dialog = new InstallFolderDialog(
            suggestedFolder, aoe3SourcePath, aoe3SourceLabel,
            profile.DisplayName,
            // An in-place overlay clones nothing, so it must not wait for a clone source.
            requiresAoe3Source: !overlayInPlace,
            // Not offered when adding another COPY of a mod: the settings live in the mod's own
            // My Games folder, which both copies already share, so there is nothing to bring.
            settingsSources: addNewSlot ? null : BuildSettingsSources(profile.Id),
            // With its My Games folder known, the copy lands before the first launch: the
            // install creates the profile (or grafts into the one the mod's own starter payload
            // or an earlier install left). Without it the copy waits for the game's first run.
            settingsBeforeFirstLaunch: !string.IsNullOrWhiteSpace(UserDataService.ResolveFolderName(profile, _config)),
            // The Browse buttons append the CLEAN folder name, and keep a pick already named
            // after the mod (raw or clean name, or the catalog's defaultFolder leaf).
            modFolderName: SafeFolderName.ForProfile(profile),
            knownFolderLeaves: SafeFolderName.KnownLeaves(profile),
            // An overlay whose game sits at the root of a drive is refused like any drive root,
            // but the message has to say why: that is where the game is, not a folder choice.
            inPlaceOverlay: overlayInPlace)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true) return;
        if (Services.HarnessMode.Block($"install {service.Profile.Id} {dialog.SelectedFolder}")) return;

        // ---- The destination must be a folder Windows can create, before ANYTHING else ----
        // The dialog already refuses a bad path as it is typed; this is the backstop for the
        // folder it returned, and it runs before the antivirus notice (which shows the path and
        // copies it to the clipboard) and long before the download. "Age of Empires 1: HD
        // Edition" used to reach Directory.CreateDirectory only after 301 MB had downloaded.
        var destCheck = InstallFolderRules.Validate(dialog.SelectedFolder, InstallFolderRules.CurrentDriveRoots());
        var destProblem = destCheck.Problem;
        if (destProblem == null)
        {
            var fileInTheWay = InstallFolderRules.FindFileInTheWay(destCheck.FullPath!);
            if (fileInTheWay != null)
                destProblem = new InstallPathProblem(InstallPathProblemKind.FileInTheWay, Detail: fileInTheWay);
        }
        if (destProblem != null)
        {
            DiagnosticLog.Write(
                $"Install refused before download — destination '{dialog.SelectedFolder}': {destProblem}");
            var refused = Strings.Format("StatusInstallFolderRefused",
                InstallFolderProblemText.Describe(destProblem, SafeFolderName.ForProfile(profile), overlayInPlace));
            SetStatus(refused);
            ShowProgressError(refused);
            return;
        }

        var installFolder = destCheck.FullPath!;
        aoe3SourcePath = dialog.Aoe3SourcePath; // may have been inferred
        var copySettingsFrom = dialog.CopySettingsFromModId;

        // ---- A CLONING install must never land on top of the real AoE3 ----
        // A clone stamps clonedAoe3:true into the manifest, and UninstallService reads
        // exactly that flag to choose between "remove only the mod's net-new files" and a
        // RECURSIVE DELETE of the whole folder — so a cloning install whose destination is
        // the user's game folder quietly arms an uninstall that wipes their AoE3. The
        // clone would also copy the game's own siblings into it, and the manifest left
        // behind makes FolderCloneService exclude that folder from every future clone
        // (producing engine-less installs).
        //
        // Exempt for an in-place overlay: that model installs there BY DESIGN, and it goes
        // through InstallModOnlyAsync, whose manifest says clonedAoe3:false — so uninstall
        // removes only what the mod added and none of the above applies.
        var aoe3Conflict = overlayInPlace ? null : FindAoe3FolderConflict(installFolder);
        if (aoe3Conflict != null)
        {
            DiagnosticLog.Write(
                $"Install refused: destination '{installFolder}' is inside the detected AoE3 at '{aoe3Conflict}'.");
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgInstallInsideAoe3Title"),
                Strings.Format("DlgInstallInsideAoe3Body", aoe3Conflict),
                ConfirmTone.Caution);
            return;
        }

        // ---- Known antivirus false positive ----
        // Some mods ship a file antivirus engines remove on sight (WoL:
        // AI3\wolai.upl). Defender quarantines it DURING extraction, VerifyExtractIntact
        // aborts, and the user has already paid for the whole download by then — so the
        // only useful moment to ask for an exclusion is here, before anything is fetched.
        // Warn-but-allow, like the disk-space confirm: the detection is a false positive
        // and plenty of users never hit it (it depends on their AV and its current model).
        if (!string.IsNullOrEmpty(profile.AntivirusFalsePositiveFile)
            && !_config.AntivirusNoticeAcknowledged)
        {
            var proceed = AntivirusExclusionDialog.ShowNotice(
                this, profile.DisplayName, profile.AntivirusFalsePositiveFile,
                installFolder, out var ackAntivirusNotice);

            // Persist the opt-out even when they cancelled — "don't ask me again" is a
            // statement about the notice, not about this particular install.
            if (ackAntivirusNotice)
            {
                _config.AntivirusNoticeAcknowledged = true;
                _config.Save();
            }
            if (!proceed) return;
        }

        // For an additional copy: guard against picking a folder that is ALREADY
        // a registered copy of this mod (would reinstall over it / desync slots).
        // (Adopting an unregistered real install is a Fase 4 follow-up.)
        if (addNewSlot)
        {
            // PathEquals compares full paths: installFolder is canonical now, and a stored path in
            // another spelling (a "/" or a trailing separator) must still count as the same copy.
            bool already = modState.AllInstallPaths().Any(p => ModState.PathEquals(p, installFolder));
            if (already)
            {
                ThemedConfirmDialog.Notice(this,
                    Strings.Get("DlgInstallCopyExistsTitle"),
                    Strings.Format("DlgInstallCopyExistsBody", installFolder),
                    ConfirmTone.Info);
                return;
            }
        }

        // Per-install discriminator for shortcuts / registry (the folder leaf).
        // null for a normal/first install → canonical names, zero change.
        string? installLabel = addNewSlot
            ? Path.GetFileName(installFolder.TrimEnd('\\', '/'))
            : null;

        // ---- Permission check ----
        // Locations like C:\Program Files (x86)\... need admin to write to. The install folder
        // usually doesn't exist yet, so probe the closest folder that DOES: the immediate parent
        // may not exist either (D:\Games\New\Mod), and probing a missing folder always reads as
        // "not writable", which used to ask for admin for no reason.
        var probeFolder = InstallFolderRules.NearestExistingAncestor(installFolder) ?? installFolder;

        // A mod whose name can't produce a registry key would otherwise clone AoE3, download the
        // payload and lay the overlay before dying at the patch step — reporting "the mod was NOT
        // installed" with ten gigabytes on disk. The name is known up front, so refuse up front.
        // KeyNameFor, never the raw display name: the same name all three key sites use.
        if (profile.PrivateSetupPath)
        {
            try { SetupPathPatcher.PrivateKeyFor(SetupPathPatcher.KeyNameFor(profile)); }
            catch (ArgumentException ex)
            {
                DiagnosticLog.Write($"Install refused before download — unusable mod name: {ex.Message}");
                var badName = Strings.Format("StatusInstallSetupPathBadName", SetupPathPatcher.MaxModNameLength);
                SetStatus(badName);
                ShowProgressError(badName);
                return;
            }
        }

        // A stock-exe total conversion also needs its own AoE3 registry key under HKLM
        // (see SetupPathPatcher), which needs admin even when the install folder itself is
        // writable — a Steam library usually is. Settled HERE, up front, so the user is asked
        // before the multi-GB download instead of the install dying after it. The engine reads
        // HKLM only; HKCU was tried and ignored.
        //
        // A writable folder never restarts the launcher for this: Windows is asked for the key
        // alone and the install carries on with every choice made above. Only a folder this
        // account cannot write restarts it elevated (and then the install is started again by
        // hand there). See EnsureInstallWritableOrElevateAsync.
        //
        // BUSY across the wait: Windows' consent prompt can sit there a while, and a second
        // Install click must not start a second install meanwhile (InstallAsync's only guard is
        // _isBusy). Released if the answer is no.
        SetBusy(true);
        bool mayWrite;
        try
        {
            mayWrite = await EnsureInstallWritableOrElevateAsync(probeFolder, installFolder, profile, resumeArguments: null);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Install permission check failed: {ex.Message}");
            SetStatus(Strings.Get("StatusElevationDenied"));
            mayWrite = false;
        }
        if (!mayWrite)
        {
            SetBusy(false);
            return;
        }

        // ---- Begin installation ----
        SetBusy(true);
        _operationIsBackgroundable = true;   // isolated below → switch-to-another-mod OK
        // The op targets the NEW folder (a copy install), not the active copy — so a DIFFERENT
        // already-installed copy of the same mod stays playable while this one installs.
        _operatingInstallPath = installFolder;
        _operatingCts = new CancellationTokenSource();
        ShowDownloadControls(true);

        // Open the colored progress panel in the sidebar with the right
        // title for an Install. The progress reporters below fill in the
        // bars / step counter / speed.
        StartProgressPanel(
            ProgressOperation.Install,
            title: Strings.Format("ProgressTitleInstalling", profile.DisplayName),
            subtitle: Strings.Get("ProgressSubDownloading"));

        ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("ProgressBarDownload");
        ProgressPanelControl.PatchProgress.Value = 0;
        ProgressPanelControl.OverallProgress.Value = 0;
        ProgressPanelControl.PatchBytesText.Text = "";
        ProgressPanelControl.OverallBytesText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";

        var nativeInstaller = new NativeInstallService();
        _activeNativeInstaller = nativeInstaller;

        // Set by the antivirus catch below and consumed AFTER the finally: showing a
        // modal from inside the catch would block the UI with the install still marked
        // busy and the progress bar frozen mid-run, because the finally that clears
        // both has not run yet.
        string? antivirusBlockedFile = null;

        try
        {
            // Each phase contributes a slice of the overall install bar. Tweaked
            // by feel: download dominates wall-clock when bandwidth is slow,
            // clone dominates when bandwidth is fast — but on average these
            // weights produce a bar that feels honest.
            //   Full install:  DL 40% | Extract 15% | Clone 25% | Mod 15% | Final 5%
            //   Mod-only:      DL 50% | Extract 20% |            Mod 25% | Final 5%
            //   Direct payload: DL 40% |             Clone 25% | Mod 30% | Final 5%
            //   Direct mod-only: DL 50% |                       | Mod 45% | Final 5%
            // A direct-payload mod (ModProfile.DirectPayloadInstall) has no separate
            // extract phase — the decompression IS the overlay, reported as ModOverlay —
            // so Extract's slice moves there. Zeroing the extract weight also keeps the
            // overlay handler's cumulative base (download + extract + clone) correct for
            // the reordered pipeline, where the clone now runs BEFORE the extraction. No
            // other arithmetic changes.
            bool isModOnly = aoe3SourcePath == null;
            bool directPayload = profile.DirectPayloadInstall;
            double weightDownload = isModOnly ? 50 : 40;
            double weightExtract  = directPayload ? 0 : (isModOnly ? 20 : 15);
            double weightClone    = isModOnly ?  0 : 25;
            double weightOverlay  = directPayload
                ? (isModOnly ? 45 : 30)
                : (isModOnly ? 25 : 15);
            // weightFinalize = 100 - (sum of above) = 5% in both cases

            // SpeedTracker per phase so the figure resets between phases instead
            // of inheriting an inflated value from the prior step.
            var speed = new SpeedTracker();

            var dlProgress = new Progress<DownloadProgress>(p =>
            {
                speed.Sample(p.BytesReceived);
                bool knowTotal = p.TotalBytes > 0;

                if (knowTotal)
                {
                    var eta = speed.EstimateTimeRemaining(p.TotalBytes - p.BytesReceived);
                    ProgressPanelControl.PatchProgress.Value = p.Percentage;
                    ProgressPanelControl.OverallProgress.Value = (p.Percentage / 100.0) * weightDownload;
                    ProgressPanelControl.PatchBytesText.Text =
                        $"{FormatBytes(p.BytesReceived)} / {FormatBytes(p.TotalBytes)}";
                    ProgressPanelControl.EtaText.Text = eta.HasValue
                        ? Strings.Format("ProgressEta", FormatDuration(eta.Value))
                        : (speed.BytesPerSecond > 0
                            ? Strings.Format("ProgressEta", Strings.Get("ProgressEtaCalculating"))
                            : "");
                }
                else
                {
                    ProgressPanelControl.PatchProgress.Value = 0;
                    ProgressPanelControl.PatchBytesText.Text = FormatBytes(p.BytesReceived);
                    ProgressPanelControl.EtaText.Text = "";
                }
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";

                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format(SpeedLabelKeyForPhase(_currentInstallPhase),
                        FormatBytes((long)speed.BytesPerSecond))
                    : "";
            });

            // Extract progress — fires while ZipFile entries are being decompressed
            // to the temp folder. Bytes are uncompressed sizes; the speed tracker
            // is reset at phase boundary to give an accurate decompression rate.
            var extractProgress = new Progress<NativeInstallService.ExtractProgress>(p =>
            {
                speed.Sample(p.BytesDone);
                double pct = p.BytesTotal > 0
                    ? (double)p.BytesDone / p.BytesTotal * 100.0
                    : (p.EntriesTotal > 0 ? (double)p.EntriesDone / p.EntriesTotal * 100.0 : 0);
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value = weightDownload + (pct / 100.0) * weightExtract;
                ProgressPanelControl.PatchBytesText.Text = $"{p.EntriesDone}/{p.EntriesTotal} files";
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Format("StatusExtractingPayload", p.EntriesDone, p.EntriesTotal);
                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format(SpeedLabelKeyForPhase(_currentInstallPhase),
                        FormatBytes((long)speed.BytesPerSecond))
                    : "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Clone progress — fires while AoE3 files are being cloned.
            var cloneProgress = new Progress<CloneProgress>(p =>
            {
                double pct = p.BytesTotal > 0
                    ? (double)p.BytesCopied / p.BytesTotal * 100.0
                    : 0;
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value = weightDownload + weightExtract + (pct / 100.0) * weightClone;
                ProgressPanelControl.PatchBytesText.Text =
                    $"{FormatBytes(p.BytesCopied)} / {FormatBytes(p.BytesTotal)}";
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
                // Show "💾 <relative file path>" so the line stays consistent
                // with the emoji-prefixed status used by other phases.
                var displayFile = p.CurrentFile.Length > 80
                    ? "..." + p.CurrentFile[^80..]
                    : p.CurrentFile;
                ProgressPanelControl.LblCurrentPatch.Text = $"💾 {displayFile}";
                ProgressPanelControl.SpeedText.Text = p.BytesPerSecond > 0
                    ? Strings.Format(SpeedLabelKeyForPhase(_currentInstallPhase),
                        FormatBytes((long)p.BytesPerSecond))
                    : "";
            });

            // Mod overlay progress — fires while extracted mod files are being
            // copied on top of the cloned AoE3 destination.
            var overlayProgress = new Progress<NativeInstallService.ModOverlayProgress>(p =>
            {
                speed.Sample(p.BytesDone);
                double pct = p.BytesTotal > 0
                    ? (double)p.BytesDone / p.BytesTotal * 100.0
                    : (p.FilesTotal > 0 ? (double)p.FilesDone / p.FilesTotal * 100.0 : 0);
                ProgressPanelControl.PatchProgress.Value = pct;
                ProgressPanelControl.OverallProgress.Value =
                    weightDownload + weightExtract + weightClone + (pct / 100.0) * weightOverlay;
                ProgressPanelControl.PatchBytesText.Text = $"{p.FilesDone}/{p.FilesTotal} files";
                ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
                ProgressPanelControl.LblCurrentPatch.Text = Strings.Format("StatusInstallingMod", p.FilesDone, p.FilesTotal);
                ProgressPanelControl.SpeedText.Text = speed.BytesPerSecond > 0
                    ? Strings.Format(SpeedLabelKeyForPhase(_currentInstallPhase),
                        FormatBytes((long)speed.BytesPerSecond))
                    : "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Status updates
            var statusProgress = new Progress<string>(s =>
            {
                SetStatus(s);
                ProgressPanelControl.LblCurrentPatch.Text = s;
            });

            // Phase changes: swap the speed label so it accurately describes
            // what the bytes/sec figure represents at each stage, and reset
            // the speed tracker so we start each phase with a clean slate.
            // The current phase also drives the emoji prefix on status text.
            var phaseProgress = new Progress<InstallPhase>(phase =>
            {
                _currentInstallPhase = phase;
                speed.Reset();
                // Clear stale per-phase labels until the next progress event arrives
                ProgressPanelControl.SpeedText.Text = "";
                ProgressPanelControl.EtaText.Text = "";
            });

            // Wire up pause to native installer
            _cloneService = nativeInstaller.CloneService;

            // When the payload above resolved to a BASELINE release rather than the newest tag,
            // stamp the baseline's tag — the manifest must name the bytes actually laid down, or
            // the chain that follows would pre-verify against a version this install never had.
            //
            // A WolPatcher payload is a snapshot of ONE version, and the profile says which
            // (PayloadResolution.Version). ResolveInstallVersion would guess — the LATEST version in
            // UpdateInfo.xml for a fresh install — which, the day a patch ships before a new
            // snapshot does, claims a version the bytes are not and hides the patch that would fix it.
            var installVersion = !string.IsNullOrEmpty(baselineVersionOverride)
                ? baselineVersionOverride
                : !string.IsNullOrEmpty(payload.Version)
                    ? payload.Version!
                    : ResolveInstallVersion(service);

            // Retry loop for corruption failures (InvalidDataException —
            // raised by the ZIP extractor when a local file header is bad,
            // or by the SHA-256 pin check when a part's hash doesn't match
            // the catalog). Both indicate the bytes on disk can't be
            // trusted, so we wipe the temp folder and ask the user whether
            // to redownload. Other exception types (OperationCanceledException,
            // network errors, IO errors during clone) skip this loop and go
            // straight to the outer catch.
            const int MaxInstallAttempts = 3;
            // Shared across the attempts on purpose. Whichever branch runs captures the
            // destination's file set once, and every later attempt reuses it — otherwise a
            // retry would read the previous attempt's half-written payload as "files that
            // were always there" and quietly drop them from the manifest's net-new list.
            // See NativeInstallService.OverlayBaseline.
            var overlayBaseline = new NativeInstallService.OverlayBaseline();
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (aoe3SourcePath != null && !overlayInPlace)
                    {
                        // Canonical sibling-mod exclusion list. When the
                        // user installs Improvement Mod and already has
                        // Wars of Liberty cloned under the AoE3 root
                        // (common Steam layout: ...\Age Of Empires 3\
                        // Wars of Liberty\), the clone phase would
                        // otherwise scoop that whole sibling install
                        // into the new destination. The helper lives on
                        // LauncherConfig so every install / repair flow
                        // shares the exact same rule — see
                        // GetSiblingInstallPaths for the contract. The
                        // clone service ALSO auto-detects mod folders
                        // via "*-manifest.json" probes as defense in
                        // depth, but the explicit list covers the
                        // config-tracked cases reliably.
                        var siblingExcludes = _config.GetSiblingInstallPaths(profile.Id);
                        if (siblingExcludes.Count > 0)
                            DiagnosticLog.Write($"Install: excluding sibling mod paths: {string.Join(" ; ", siblingExcludes)}");

                        // Full install: clone AoE3 + overlay mod
                        await nativeInstaller.InstallAsync(
                            profile,
                            installVersion,
                            payloadUrls,
                            aoe3SourcePath,
                            installFolder,
                            dlProgress,
                            cloneProgress,
                            statusProgress,
                            phaseProgress,
                            extractProgress,
                            overlayProgress,
                            payloadSha256: payloadSha256,
                            extraExcludedSubtrees: siblingExcludes,
                            installLabel: installLabel,
                            overlayBaseline: overlayBaseline,
                            ct: _operatingCts!.Token);
                    }
                    else
                    {
                        // Mod-only: just download and copy mod files
                        await nativeInstaller.InstallModOnlyAsync(
                            profile,
                            installVersion,
                            payloadUrls,
                            installFolder,
                            dlProgress,
                            statusProgress,
                            phaseProgress,
                            extractProgress,
                            overlayProgress,
                            payloadSha256: payloadSha256,
                            installLabel: installLabel,
                            overlayBaseline: overlayBaseline,
                            ct: _operatingCts!.Token);
                    }
                    break; // success — exit retry loop
                }
                catch (InvalidDataException ex)
                {
                    DiagnosticLog.Write(
                        $"Install attempt {attempt}/{MaxInstallAttempts} failed with corrupted payload: {ex.Message}");

                    bool canRetry = attempt < MaxInstallAttempts;
                    bool userAgreesToRetry = canRetry && ThemedConfirmDialog.Ask(this,
     Strings.Get("DlgInstallRetryCorruptTitle"),
     Strings.Format("DlgInstallRetryCorruptBody", attempt, MaxInstallAttempts),
     Strings.Get("DlgYes"), Strings.Get("DlgNo"), ConfirmTone.Caution);

                    if (!userAgreesToRetry)
                    {
                        // Either the user declined or we burned every attempt.
                        // Surface a clear message via the outer error handler.
                        if (!canRetry)
                        {
                            throw new InvalidDataException(
                                Strings.Format("StatusInstallCorruptedGaveUp", MaxInstallAttempts), ex);
                        }
                        throw;
                    }

                    // Wipe the bad bytes so the next attempt downloads fresh.
                    NativeInstallService.CleanupTempPayload();

                    // Repaint the progress block so the user sees we're
                    // starting over (not just stuck on the prior step).
                    SetStatus(Strings.Format("StatusInstallRetrying", attempt + 1, MaxInstallAttempts));
                    ProgressPanelControl.PatchProgress.Value = 0;
                    ProgressPanelControl.OverallProgress.Value = 0;
                    ProgressPanelControl.PatchBytesText.Text = "";
                    ProgressPanelControl.OverallBytesText.Text = "";
                    ProgressPanelControl.SpeedText.Text = "";
                    ProgressPanelControl.EtaText.Text = "";
                    ProgressPanelControl.LblCurrentPatch.Text =
                        Strings.Format("StatusInstallRetrying", attempt + 1, MaxInstallAttempts);
                }
            }

            ProgressPanelControl.PatchProgress.Value = 100;
            ProgressPanelControl.OverallProgress.Value = 100;

            // Point the launcher at the new install and remember which
            // version we just laid down. For WolPatcher mods CheckAsync
            // re-hashes the data files on next launch and may refine the
            // version string, so this is just a hint. For GitHubReleases
            // mods the tag IS the version, so persisting it here is what
            // makes the StatusCard render "Installed v1.5" on next launch
            // without waiting for a manifest fetch.
            var installState = _config.GetState(profile.Id);
            if (addNewSlot
                && !string.IsNullOrEmpty(installState.InstallPath)
                && !ModState.PathEquals(installState.InstallPath, installFolder))
            {
                // "Install another copy" NEVER auto-switches you to the new copy — it registers
                // it in the copy list at its snapshot version, and you switch to it by hand when
                // you want it. This keeps you on (and possibly playing) your current copy while
                // the new one installs in the background. It updates when you switch to it.
                var leaf = Path.GetFileName(installFolder.TrimEnd('\\', '/'));
                installState.RegisterInstall(installFolder, leaf);
                newCopyInstallId = installState.OtherInstalls
                    .FirstOrDefault(i => ModState.PathEquals(i.InstallPath, installFolder))?.Id ?? "";
                // Do NOT stamp the copy with installVersion — that's the ACTIVE copy's
                // detected version, not this NEW copy's. The payload snapshot can be an
                // older version than the active copy, so claiming the active version
                // would hide a needed update (no Update CTA when you switch to it, since
                // it'd read "already on that version"). Leave it unknown; the first
                // switch re-detects the copy's real version from its own data\ files
                // (the check-cache is invalidated on switch — see SwitchActiveInstallAsync).
                keptCurrentActive = true;
            }
            if (!keptCurrentActive)
            {
                installState.InstallPath = installFolder;
                if (!string.IsNullOrEmpty(installVersion))
                    installState.LastKnownVersion = installVersion;
            }

            // The settings the player asked to bring over from another mod. RECORDED here and
            // attempted below, because the attempt can still come back "not yet": Age of Empires
            // III creates My Games\<mod>\Users3\<profile>.xml on its FIRST run, and the import
            // creates that profile itself only when the mod's My Games folder is known and the mod
            // ships no starter profile of its own. Otherwise the marker waits for a launch. See
            // ModState.PendingSettingsImportFrom and GameSettingsStore.ImportFrom.
            if (!string.IsNullOrWhiteSpace(copySettingsFrom))
                installState.PendingSettingsImportFrom = copySettingsFrom!;
            _config.Save();

            // Some mods need their My Games folder to already have a shape before they will
            // start at all — the folder skeleton, AI personalities, a starter profile. Seeded
            // here, after the manifest exists (the record of what we created lives in it) and
            // before the verify, so a failure is reported against an install that is otherwise
            // complete. Copy-if-absent: a reinstall never touches the player's saves.
            await ApplyUserDataPayloadAsync(installFolder, profile, installVersion);

            // Try it NOW — after the user-data payload above, so a mod's own starter profile is
            // in place first and gets grafted rather than shadowed — so the very first launch
            // already has the settings. Best-effort and non-fatal: the marker survives a "not
            // yet" and a later launch settles it.
            if (!string.IsNullOrWhiteSpace(copySettingsFrom))
            {
                try
                {
                    var importResult = Services.GameSettingsStore.ApplyPendingImport(profile, _config);
                    DiagnosticLog.Write(
                        $"GameSettings: post-install import for '{profile.Id}' from " +
                        $"'{copySettingsFrom}' -> {importResult?.ToString() ?? "nothing pending"}.");
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"GameSettings: post-install import failed: {ex.Message}");
                }
            }

            // Verify installation. VerifyInstallation is now profile-aware —
            // it always checks the probe file + spot-checks zero-byte content
            // files, and additionally applies the WoL-specific markers
            // (art\zulushield\, .bar archives, sound\, AI3\) when the active
            // profile uses the WolPatcher mechanism. Non-WoL mods get the
            // generic layer only, so no false positives.
            // Automatic post-install recheck: structural only (hashPass:false).
            // The full hash pass would re-read the multi-GB overlay we just wrote
            // for no gain; the explicit "Verify files" action is where it belongs.
            var engineSuffix = Strings.Get("VerifyEngineSuffix");
            var verifyResult = await Task.Run(() => IntegrityService.ToLegacy(
                IntegrityService.Diagnose(installFolder, profile, new DiagnoseOptions(HashPass: false)),
                engineSuffix));
            int totalProblems = verifyResult.MissingItems.Count + verifyResult.CorruptItems.Count;
            if (totalProblems == 0)
            {
                installSucceeded = true;
                SetStatus(Strings.Format(
                    "StatusInstallSuccessVerified", verifyResult.TotalFilesChecked, profile.DisplayName));
                ShowProgressCompleted("ProgressTitleCompleted",
                    Strings.Format(
                        "StatusInstallSuccessVerified", verifyResult.TotalFilesChecked, profile.DisplayName));
                // Install succeeded — the multi-GB payload in %Temp% is no longer
                // needed (a Repair re-downloads). Free it now instead of waiting
                // for the next launch. Off-thread so the GB delete doesn't block UI.
                _ = System.Threading.Tasks.Task.Run(NativeInstallService.TryCleanupTemp);
            }
            else
            {
                SetStatus(Strings.Format("StatusInstallIncomplete", totalProblems));
                DiagnosticLog.Write($"Install verification: {totalProblems} problems found.");
                foreach (var m in verifyResult.MissingItems)
                    DiagnosticLog.Write($"  [missing] {m}");
                foreach (var c in verifyResult.CorruptItems)
                    DiagnosticLog.Write($"  [corrupt/empty] {c}");
                ShowProgressError(Strings.Format("StatusInstallIncomplete", totalProblems));
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus(Strings.Get("StatusCancelledUpdate"));
            ShowProgressCancelled();
        }
        catch (Services.InstallBaseGameMissingException ex)
        {
            // The AoE3 base wasn't cloned (0 files) — the mod would ship
            // unplayable (missing engine DLLs + data\*.xml). Distinct from a
            // corrupt payload (no retry); surface a clear, localized cause so
            // the user knows to check their AoE3 install / exclusions rather
            // than blaming the mod download.
            DiagnosticLog.Write($"Install aborted — AoE3 base not cloned: {ex}");
            SetStatus(Strings.Get("StatusInstallBaseMissing"));
            ShowProgressError(Strings.Get("StatusInstallBaseMissing"));
        }
        catch (Services.SetupPathKeyAccessException ex)
        {
            DiagnosticLog.Write($"Install aborted — the private registry key needs admin: {ex}");
            SetStatus(Strings.Get("StatusPrivateKeyNeedsAdmin"));
            ShowProgressError(Strings.Get("StatusPrivateKeyNeedsAdmin"));
        }
        catch (Services.SetupPathPatchException ex)
        {
            // The mod declares privateSetupPath but its executable isn't one we can point at
            // a key of its own. Fatal on purpose: letting it through leaves a mod that reads
            // the BASE GAME's key and quietly loads vanilla from the player's bin\, which
            // presents as "I installed the mod and nothing changed".
            DiagnosticLog.Write($"Install aborted — cannot patch the setup path: {ex}");
            var patchMsg = Strings.Format("StatusInstallSetupPathFailed", Path.GetFileName(ex.ExePath));
            SetStatus(patchMsg);
            ShowProgressError(patchMsg);
        }
        catch (Services.PayloadFileBlockedException ex)
        {
            // Windows Defender (or another AV) quarantined a mod file mid-install —
            // a known false positive (e.g. AI3\wolai.upl). A retry re-fails unless the
            // user excludes the folders first, so the dialog names them and copies
            // them; the status line keeps only the short version, because a paragraph
            // with two absolute paths is unreadable there.
            DiagnosticLog.Write($"Install aborted — antivirus blocked payload file: {ex}");
            var msg = Strings.Format("InstallDefenderBlocked", ex.BlockedFile);
            SetStatus(msg);
            ShowProgressError(msg);
            antivirusBlockedFile = ex.BlockedFile;
        }
        catch (Exception ex)
        {
            SetStatus($"Error: {ex.Message}");
            DiagnosticLog.Write($"Install failed: {ex}");
            ShowProgressError(ex.Message);
        }
        finally
        {
            _cloneService = null;
            if (ReferenceEquals(_activeNativeInstaller, nativeInstaller)) _activeNativeInstaller = null;
            SetBusy(false);
            ShowDownloadControls(false);
            ResetProgressUI();
            _currentInstallPhase = InstallPhase.None;
        }

        // Now that the busy state is cleared and the progress strip is reset, it is
        // safe to open the modal that names the folders to exclude.
        if (antivirusBlockedFile != null)
            AntivirusExclusionDialog.ShowBlocked(this, antivirusBlockedFile, installFolder);

        if (installSucceeded)
        {
            // The mod is now durably cache-eligible (installed, not just
            // "operating"): reset the per-session fetch guards and re-kick so
            // its images land in mod-assets\ even if an earlier in-flight
            // attempt failed, and so the detail-panel screenshots download on
            // next open. Cheap when the earlier attempt succeeded — warm-cache
            // resolve + conditional GETs. Uses the op's OWN profile (`service`),
            // not the displayed mod (the user may have switched away).
            _assetFetchAttempted.Remove(service.Profile.Id);
            _screenshotFetchAttempted.Remove(service.Profile.Id);
            _ = EnsureModAssetsAsync(service.Profile);
        }

        var installContext = addNewSlot ? InstallCompletion.Copy : InstallCompletion.Fresh;

        // A copy install that KEPT the current active copy (the user was playing another one):
        // the new copy is registered inactive at its snapshot version. Don't CheckAsync /
        // auto-continue against the still-active OTHER copy — just announce the new copy; it
        // updates when the user switches to it. Refresh the banner so the copy list updates.
        if (keptCurrentActive)
        {
            if (installSucceeded)
            {
                RefreshActiveModBanner();

                // Option A ("install from scratch, then update" for a copy): when it's
                // SAFE, auto-switch to the new copy and bring it fully current, so a copy
                // ends up ready like a first install — instead of sitting at its snapshot
                // until the user switches by hand. Reuses the ACTIVE-install update flow
                // (the copy becomes active first), so no non-active/background-update
                // plumbing: SwitchActiveInstallAsync re-checks the copy (detecting its real
                // version + pending), then MaybeAutoContinueUpdateAfterInstall patches it.
                // Gated: only when NO game is running (a switch is blocked mid-game) and the
                // copy's mod is still the displayed/active one (the user didn't switch mods
                // during the background install). If not safe, fall back to the old behavior
                // (announce the copy; it updates when the user switches to it by hand).
                bool broughtCurrent = false;
                if (!_isGameRunning
                    && !string.IsNullOrEmpty(newCopyInstallId)
                    && string.Equals(service.Profile.Id, _updateService.Profile.Id,
                        StringComparison.OrdinalIgnoreCase))
                {
                    DiagnosticLog.Write(
                        $"Copy install: auto-switching to new copy '{newCopyInstallId}' to bring it current.");
                    await SwitchActiveInstallAsync(newCopyInstallId);
                    broughtCurrent = await MaybeAutoContinueUpdateAfterInstall(InstallCompletion.Copy);
                }

                // Only bell "Copy installed" here when we did NOT continue into an update;
                // when we did, ApplyAsync raises the final bell (like the fresh-install tail).
                if (!broughtCurrent)
                    RaiseInstalledBell(service, isCopy: true, keptCopyVersion);
            }
            return;
        }

        // If the user switched to another mod while this install ran in the background, the
        // CheckAsync + auto-continue below would evaluate the now-DISPLAYED mod, patching the
        // wrong one and mis-labelling the bell. Refresh the INSTALLED mod's cache instead and
        // announce it; its pending patches surface as an Update CTA when the user returns to
        // it. (Mirrors ApplyAsync's tail guard.)
        if (!string.Equals(service.Profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            if (installSucceeded)
            {
                ForgetCheckResult(service.Profile.Id);
                RaiseInstalledBell(service, installContext == InstallCompletion.Copy,
                    service.CurrentVersion?.Ver ?? "");
            }
            return;
        }

        // Re-check to detect the freshly installed mod
        InvalidateActiveModCheckCache();
        await CheckAsync();

        // "Todo corrido": if the freshly-installed payload landed BEHIND the
        // latest version, continue straight into the update flow instead of
        // leaving the user to click Update separately. No-op in the normal
        // case — the byte-faithful payload is already the latest, so the
        // recheck finds nothing pending and this returns immediately.
        if (installSucceeded)
        {
            bool continuedIntoUpdate = await MaybeAutoContinueUpdateAfterInstall(installContext);
            // If nothing was pending (payload already at the latest version), the
            // auto-continue didn't run — announce the install here with the installed
            // version. When it DID continue, ApplyAsync raises the bell (final version).
            if (!continuedIntoUpdate)
                RaiseInstalledBell(service, installContext == InstallCompletion.Copy,
                    service.CurrentVersion?.Ver ?? "");
        }
    }

    /// <summary>
    /// Whether a completed <see cref="ApplyAsync"/> should announce an INSTALL (and which
    /// kind) instead of an update. Threaded from <see cref="InstallAsync"/> through the
    /// auto-continue chain; the genuine-update callers leave it <see cref="None"/>.
    /// </summary>
    private enum InstallCompletion { None, Fresh, Copy }

    /// <summary>The command-line token for an install context ("fresh", "copy"), or null.</summary>
    private static string? ContextTokenOf(InstallCompletion context) => context switch
    {
        InstallCompletion.Fresh => Services.UpdateNowArg.Fresh,
        InstallCompletion.Copy => Services.UpdateNowArg.Copy,
        _ => null,
    };

    private static InstallCompletion InstallCompletionOf(string? token) => token switch
    {
        Services.UpdateNowArg.Fresh => InstallCompletion.Fresh,
        Services.UpdateNowArg.Copy => InstallCompletion.Copy,
        _ => InstallCompletion.None,
    };

    /// <summary>Raise the "Installation complete" / "Copy installed" bell, attributed to the
    /// given mod's service (NOT necessarily the displayed one — a background op may finish
    /// after the user switched away).</summary>
    private void RaiseInstalledBell(UpdateService svc, bool isCopy, string version)
    {
        var v = string.IsNullOrEmpty(version) ? "?" : version;
        _notifications.RaiseInstalled(
            svc.Profile.Id, v,
            NoticeText.Of(isCopy ? "NotifCopyInstalledTitle" : "NotifInstalledTitle"),
            NoticeText.Of(isCopy ? "NotifCopyInstalledBody" : "NotifInstalledBody",
                svc.Profile.DisplayName, v));
    }

    /// <summary>
    /// After a fresh install, auto-runs the update flow when the installed
    /// payload is recognized but still behind the latest version. Gated so it
    /// only fires for a WolPatcher install that is valid, version-recognized,
    /// has pending patches, and isn't pinned — otherwise it's a no-op. Keeps
    /// install→update a single continuous flow without a second user click.
    /// </summary>
    private async Task<bool> MaybeAutoContinueUpdateAfterInstall(InstallCompletion installContext)
    {
        if (!_checkResultCache.TryGetValue(_updateService.Profile.Id, out var result))
            return false;

        // GitHubReleases: a mod that ships patch-only releases installs onto its BASELINE, which
        // may be several versions behind. Chain straight to the latest instead of leaving the
        // player there — being behind is not cosmetic here, the multiplayer fingerprint gate would
        // refuse to let them join a game until they pressed Update.
        //
        // Inert until a modder actually publishes that way: today a fresh install already lands on
        // the target tag, so the equality check below returns false. No recursion either —
        // RepairInstallAsync's tail calls CheckAsync but never this.
        if (_updateService.Profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases)
        {
            if (!DeltaPatchService.IsEligible(_updateService.Profile)) return false;
            if (!result.IsValidInstall) return false;
            if (result.CurrentVersion == null) return false;   // unrecognized → don't auto-act
            if (IsUpdatePausedByPin(result)) return false;     // user pinned this version

            var target = EffectiveGitHubTag(_updateService.Profile);
            if (string.IsNullOrWhiteSpace(target)) return false;
            if (string.Equals(result.CurrentVersion.Ver, target, StringComparison.OrdinalIgnoreCase))
                return false;                                  // the baseline WAS the target

            DiagnosticLog.Write(
                $"Auto-continue: fresh install at '{result.CurrentVersion.Ver}' is behind " +
                $"'{target}' → chaining to it.");
            await RepairInstallAsync(asUpdate: true, installContext: installContext);
            return true;
        }

        if (_updateService.Profile.UpdateMechanism != ModUpdateMechanism.WolPatcher)
            return false;
        if (!result.IsValidInstall) return false;
        if (result.CurrentVersion == null) return false;       // unrecognized → don't auto-act
        if (result.PendingDownloads.Count == 0) return false;  // already at latest
        if (IsUpdatePausedByPin(result)) return false;         // user pinned this version

        DiagnosticLog.Write(
            $"Auto-continue: fresh install at {result.CurrentVersion.Ver} has " +
            $"{result.PendingDownloads.Count} pending patch(es) → running update.");
        await ApplyUpdateWithElevationCheckAsync(installContext);
        return true;
    }

    /// <summary>
    /// Records, in the diagnostic log only, whether the user already has data under
    /// <c>Documents\My Games\&lt;profile.UserDataFolder&gt;</c> before a fresh install.
    /// Skipped when the active mod declares no user-data folder.
    ///
    /// <para><b>This used to open a modal</b> (<c>UserDataAlertDialog</c>) offering to
    /// back that folder up. It was removed: it interrupted every fresh install at the
    /// moment the user had already committed to installing, and a backup is something
    /// they can ask for instead — the gear menu's "Create backup now" and Properties →
    /// USER DATA both still do it, through the same
    /// <see cref="CreateUserDataBackupCore"/>.</para>
    ///
    /// <para>The detection is KEPT rather than deleted with the dialog because the log
    /// line is the only evidence that prior data existed at install time. Nothing here
    /// reads or writes the folder — the launcher never deletes user data.</para>
    /// </summary>
    private void LogPreExistingUserData()
    {
        var profile = _updateService.Profile;
        var userDataFolderName = UserDataService.ResolveFolderName(profile, _config);
        if (string.IsNullOrEmpty(userDataFolderName))
        {
            DiagnosticLog.Write(
                $"User-data alert: profile '{profile.Id}' has no userDataFolder; skipping.");
            return;
        }

        var folder = UserDataService.GetUserDataFolder(userDataFolderName);
        DiagnosticLog.Write(
            $"User-data alert check ({profile.DisplayName}). Probing path: '{folder ?? "(null)"}'");

        if (string.IsNullOrEmpty(folder))
        {
            DiagnosticLog.Write("  -> Documents path could not be resolved; skipping alert.");
            return;
        }

        if (!Directory.Exists(folder))
        {
            DiagnosticLog.Write("  -> Folder does not exist; skipping alert.");
            return;
        }

        if (!UserDataService.HasExistingUserData(userDataFolderName))
        {
            DiagnosticLog.Write("  -> Folder exists but is empty; skipping alert.");
            return;
        }

        DiagnosticLog.Write(
            $"Pre-existing user data detected for '{profile.Id}' at '{folder}'. " +
            "Not prompting — backups are available on demand from the gear menu " +
            "and Properties → USER DATA.");
    }

    /// <param name="target">A mod that is not on screen (the automatic update), with
    /// <paramref name="targetPending"/> its patches; null = the mod on screen.</param>
    private async Task ApplyAsync(InstallCompletion installContext = InstallCompletion.None,
        UpdateService? target = null, List<DownloadInfo>? targetPending = null)
    {
        if (_isBusy) return;
        // Capture the operating service + downloads so a mid-op mod switch (background op)
        // can repoint _updateService/_pendingDownloads without corrupting THIS update or
        // mis-attributing its completion to the mod the user switched to.
        var svc = target ?? _updateService;
        var pending = target != null ? targetPending ?? new List<DownloadInfo>() : _pendingDownloads;
        if (!ConfirmUpdateSpaceOk(svc.InstallPath, pending)) return;
        var previousOperating = _operatingService;
        _operatingService = svc;
        try
        {
            await ApplyCoreAsync(installContext, svc, pending);
        }
        finally
        {
            _operatingService = previousOperating;
        }
    }

    private async Task ApplyCoreAsync(InstallCompletion installContext, UpdateService svc, List<DownloadInfo> pending)
    {
        SetBusy(true);
        _operatingModId = svc.Profile.Id;
        _lastOperationModId = svc.Profile.Id;
        _operatingInstallPath = svc.InstallPath;
        _operationIsBackgroundable = true;   // svc/pending captured above → switch-to-another-mod OK
        _operatingCts = new CancellationTokenSource();
        ShowDownloadControls(true);
        var fromVersion = svc.CurrentVersion?.Ver ?? "?";
        var toVersion = svc.LatestVersion?.Ver ?? "?";
        StartProgressPanel(
            ProgressOperation.Update,
            title: Strings.Format("ProgressTitleUpdating", svc.Profile.DisplayName),
            subtitle: Strings.Format("ProgressUpdating", fromVersion, toVersion),
            retry: () => ApplyAsync(installContext, svc == _updateService ? null : svc, pending));

        bool succeeded = false;
        try
        {
            var statusReporter = new Progress<string>(SetStatus);
            var progressReporter = new Progress<UpdateProgress>(OnProgress);
            var phaseReporter = new Progress<UpdatePhase>(phase =>
            {
                _currentUpdatePhase = phase;
            });
            var journalPath = svc.InstallPath;
            await svc.ApplyUpdatesAsync(
                pending, progressReporter, statusReporter, phaseReporter, _operatingCts!.Token,
                beforeFirstWrite: () =>
                {
                    if (!string.IsNullOrEmpty(journalPath))
                        Services.OperationJournal.Begin("update", svc.Profile.Id, journalPath);
                });
            succeeded = true;
            if (!string.IsNullOrEmpty(journalPath)) Services.OperationJournal.Clear(journalPath);
        }
        catch (OperationCanceledException)
        {
            // A cancelled patch rolls itself back (ArchiveService restores its backup), so the
            // install is coherent at the last patch that finished — nothing is left half-laid.
            if (!string.IsNullOrEmpty(svc.InstallPath)) Services.OperationJournal.Clear(svc.InstallPath);
            SetStatus(Strings.Get("StatusCancelledUpdate"));
            ShowProgressCancelled();
        }
        catch (Exception ex)
        {
            SetStatus($"Error: {ex.Message}");
            DiagnosticLog.Write($"Update failed: {ex}");
            ShowProgressError(ex.Message);
        }
        finally
        {
            SetBusy(false);
            ShowDownloadControls(false);
            ResetProgressUI();
            _currentUpdatePhase = UpdatePhase.None;
        }

        if (succeeded)
        {
            ShowProgressCompleted("ProgressTitleCompleted",
                Strings.Format("ProgressUpdating", fromVersion, toVersion));

            // Notification bell + tray toast. Routed through the NotificationCenter so it
            // lands in the bell history AND (via ToastRequested → ShowToast) raises the
            // tray balloon. When this ApplyAsync is the auto-continue leg of a FRESH
            // install (installContext set), announce it as an install / copy install
            // instead of "Update complete" — a fresh install chains install → update, and
            // the user's mental model is "I installed", not "I updated". A genuine update
            // (installContext None) keeps the "Update complete" bell exactly as before.
            if (installContext != InstallCompletion.None)
                RaiseInstalledBell(svc, installContext == InstallCompletion.Copy, toVersion);
            else
                _notifications.RaiseUpdateFinished(
                    svc.Profile.Id, toVersion,
                    NoticeText.Of("NotifUpdateFinishedTitle"),
                    NoticeText.Of("NotifUpdateFinishedBody",
                        svc.Profile.DisplayName,
                        string.IsNullOrEmpty(toVersion) ? "?" : toVersion));

            // If the post-update reconcile reverted an incompatible translation,
            // tell the user instead of silently switching them to English.
            ShowTranslationRevertNotice(svc.LastTranslationRevertNotice);
            svc.LastTranslationRevertNotice = null;
        }

        // Refresh the mod this op belongs to. If the user switched away while it ran
        // (background op), just drop its stale cache — its UI refreshes when they switch
        // back; don't CheckAsync the now-displayed OTHER mod off this update.
        if (succeeded)
        {
            if (string.Equals(_updateService.Profile.Id, svc.Profile.Id, StringComparison.OrdinalIgnoreCase))
            {
                InvalidateActiveModCheckCache();
                await CheckAsync();
            }
            else
            {
                ForgetCheckResult(svc.Profile.Id);
            }
        }
    }

    private void OnProgress(UpdateProgress p)
    {
        // Per-patch progress (current operation — same as install)
        double patchPct = 0;
        if (p.PatchBytesTotal > 0)
        {
            patchPct = (double)p.PatchBytesDone / p.PatchBytesTotal * 100.0;
            ProgressPanelControl.PatchProgress.Value = patchPct;
            ProgressPanelControl.PatchBytesText.Text = $"{FormatBytes(p.PatchBytesDone)} / {FormatBytes(p.PatchBytesTotal)}";
        }
        else
        {
            ProgressPanelControl.PatchProgress.Value = 0;
            ProgressPanelControl.PatchBytesText.Text = "";
        }

        // Total progress (overall update — same as install)
        if (p.OverallBytesTotal > 0)
        {
            ProgressPanelControl.OverallProgress.Value = (double)p.OverallBytesDone / p.OverallBytesTotal * 100.0;
            ProgressPanelControl.OverallBytesText.Text = $"{ProgressPanelControl.OverallProgress.Value:0}%";
        }

        // Status line under the bars — phase-aware so the user always knows
        // whether we're downloading, verifying, or applying.
        ProgressPanelControl.LblCurrentPatch.Text = Strings.Format(
            UpdateStatusKeyForPhase(_currentUpdatePhase),
            p.PatchToVersion,
            p.CurrentStep, p.TotalSteps);

        // Drive the progress-panel subtitle and step counter — these are
        // what the user sees in the inline panel at the bottom of the
        // sidebar.
        ProgressPanelControl.ProgressSubtitleText.Text = Strings.Format("ProgressPatchSubtitle",
            p.CurrentStep, p.TotalSteps, p.PatchFromVersion, p.PatchToVersion);
        ProgressPanelControl.ProgressStepText.Text = Strings.Format(
            "ProgressStepFormat", p.CurrentStep, p.TotalSteps);

        // Speed label — phase-aware (Download / Verify / Apply)
        ProgressPanelControl.SpeedText.Text = p.BytesPerSecond > 0
            ? Strings.Format(UpdateSpeedLabelKeyForPhase(_currentUpdatePhase),
                FormatBytes((long)p.BytesPerSecond))
            : "";
        ProgressPanelControl.EtaText.Text = p.Eta.HasValue
            ? Strings.Format("ProgressEta", FormatDuration(p.Eta.Value))
            : (p.BytesPerSecond > 0 ? Strings.Format("ProgressEta", Strings.Get("ProgressEtaCalculating")) : "");
    }

    /// <summary>
    /// Picks the status-line text key for the current update sub-phase, so
    /// the line just above the bars reads naturally:
    ///   "📥 Downloading 1.1.1d (13/26)..."
    ///   "✓ Verifying 1.1.1d (13/26)..."
    ///   "🔧 Applying 1.1.1d (13/26)..."
    /// </summary>
    private static string UpdateStatusKeyForPhase(UpdatePhase phase) => phase switch
    {
        UpdatePhase.Download => "ProgressPatchStatusDownloading",
        UpdatePhase.Verify   => "ProgressPatchStatusVerifying",
        UpdatePhase.Apply    => "ProgressPatchStatusApplying",
        _                    => "ProgressPatchOf",
    };

    /// <summary>Helper to build a SolidColorBrush from a hex string.</summary>
    private static System.Windows.Media.Brush Brush(string color) =>
        (System.Windows.Media.Brush)
            new System.Windows.Media.BrushConverter().ConvertFromString(color)!;

    /// <summary>
    /// Builds a styled menu-item tooltip with a bold title and a regular
    /// description line below it. The outer chrome (dark background, border,
    /// shadow, rounded corners) comes from the implicit ToolTip Style in
    /// MainWindow.xaml — this method only fills in the content.
    /// </summary>
    private static System.Windows.Controls.ToolTip BuildMenuTooltip(string title, string description)
    {
        // MaxWidth is set on the TextBlocks THEMSELVES (not just the ToolTip
        // template) because a gear ContextMenu renders in a separate popup that
        // doesn't inherit MainWindow's ToolTip style — so without this the text
        // measures at infinite width and gets clipped to one line. With a bounded
        // MaxWidth + Wrap, WPF wraps the description to multiple lines reliably.
        const double TooltipContentMaxWidth = 320;
        var titleBlock = new System.Windows.Controls.TextBlock
        {
            Text = title,
            Foreground = Brush("White"),
            FontSize = (double)Application.Current.FindResource("FontSizeBody"),
            FontWeight = System.Windows.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = TooltipContentMaxWidth,
        };
        var descBlock = new System.Windows.Controls.TextBlock
        {
            Text = description,
            Foreground = Brush("#aaa"),
            FontSize = (double)Application.Current.FindResource("FontSizeBody"),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = TooltipContentMaxWidth,
            Margin = new Thickness(0, 4, 0, 0),
        };

        var stack = new System.Windows.Controls.StackPanel();
        stack.Children.Add(titleBlock);
        stack.Children.Add(descBlock);

        return new System.Windows.Controls.ToolTip { Content = stack };
    }

    // ------------------------------------------------------------------------
    // Game launch
    // ------------------------------------------------------------------------

    /// <summary>
    /// Process-name (no extension) of the active mod's game executable —
    /// what <c>Process.GetProcessesByName</c> wants when we need to
    /// detect the game running, kill it, or watch for it exiting.
    /// </summary>
    private string GameProcessName() =>
        Path.GetFileNameWithoutExtension(_updateService.Profile.GameExecutable);

    /// <summary>
    /// Click handler for the unified primary button. Dispatches based on
    /// the current <see cref="_primaryAction"/>: Install kicks off the
    /// install flow, Play launches the game, Update applies pending
    /// patches, Stop kills the running game. Setting the action lives in
    /// <see cref="SetPrimaryAction"/>; this handler is just routing.
    /// </summary>
    private async void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        switch (_primaryAction)
        {
            case PrimaryAction.Install:
                await InstallAsync();
                break;
            case PrimaryAction.Update:
                if (!EnsureGameNotRunning()) return;
                // Route by mechanism, mirroring UpdateButton_Click: a
                // GitHubReleases update is a re-overlay of the release zip, while
                // ApplyUpdateWithElevationCheckAsync applies _pendingDownloads —
                // which is ALWAYS empty for GitHubReleases, so sending it there
                // would leave the button doing nothing at all.
                // Gate on the MECHANISM, not on GitHubUpdateAvailable(): that
                // predicate needs a KNOWN installed version, so it's false for a
                // detected install whose version we don't know — the very case
                // that also raises this CTA. ApplyCheckResult only sets
                // PrimaryAction.Update for a GitHubReleases mod when an update is
                // genuinely on offer, so the mechanism alone is the right switch.
                if (_updateService.Profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases)
                {
                    if (MayLeaveTestVersion()) await RepairInstallAsync(asUpdate: true);
                }
                else
                    await ApplyUpdateWithElevationCheckAsync();
                break;
            case PrimaryAction.Stop:
                StopButton_Click(sender, e);
                break;
            case PrimaryAction.Play:
                ExecutePlay(sender, e);
                break;
        }
    }

    /// <summary>
    /// Stamps "this mod was played just now" on the mod's own state. Feeds the
    /// most-recently-played ordering + the "Played X ago" hint in the MODS switcher;
    /// it never changes which mod is ACTIVE (see <see cref="ModState.LastPlayedUtc"/>).
    ///
    /// Saves SYNCHRONOUSLY, unlike the fire-and-forget save on a mod switch: the
    /// dashboard launch can be followed immediately by a hard exit
    /// (CloseLauncherOnGameStart), which would race a backgrounded write and lose the
    /// stamp. It's one small JSON write, once per game launch — not a hot path.
    /// Whole body is best-effort: bookkeeping must never break launching a game.
    /// </summary>
    private void MarkModPlayed(string? modId)
    {
        if (string.IsNullOrWhiteSpace(modId)) return;
        try
        {
            _config.GetState(modId!).LastPlayedUtc = DateTime.UtcNow;
            _config.Save();
            DiagnosticLog.Write($"Marked '{modId}' as last played.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MarkModPlayed('{modId}') failed (non-fatal): {ex.Message}");
        }
    }

    /// <summary>The actual "launch the game" flow — extracted so the
    /// primary-button dispatcher can call it without re-running the
    /// state-mode check it already did.</summary>
    private void ExecutePlay(object sender, RoutedEventArgs e)
    {
        if (_isGameRunning) return; // Already running

        try
        {
            // Remember WHICH mod is being played before anything can change it — the player may
            // switch mods in the launcher while the game runs, and OnGameExited has to store the
            // settings against the mod that was actually played.
            _settingsSyncProfile = _updateService.Profile;

            var launch = GameLauncher.Launch(_config, _updateService.InstallPath, _updateService.Profile);

            // Remember WHICH process we started. Tracking by executable name can't tell
            // Wars of Liberty from the stock game (both run age3y.exe), so the monitor and
            // Stop would act on whichever copy happened to be open.
            _gameProcessId = launch.ProcessId;
            _gameStartedUtc = DateTime.UtcNow;
            _stopRequestedByUser = false;

            // Windows demanded elevation for this exe, so we lost the re-parented launch
            // and the user paid a UAC prompt. Don't interrupt them now — a modal over a
            // game that is opening steals focus and can knock AoE3 out of fullscreen —
            // park it and offer the fix once the game exits.
            if (launch.NeededElevation) _pendingCompatLayerExe = launch.ExePath;

            // Only after Launch returned without throwing — a failed launch (missing
            // exe) must not count as "played". Before the CloseLauncherOnGameStart
            // early-return below, or that path would never record it.
            MarkModPlayed(_updateService.Profile.Id);

            // A game opened from here ends a quick-match search: no card is shown over a running
            // game, so a rival who joined would wait in a room whose host is playing something
            // else. (A quick match's own match is launched from the room, after the search ended.)
            if (MultiplayerView?.IsQuickMatchSearching == true)
                _ = MultiplayerView.CancelQuickMatchAsync(Controls.MultiplayerTab.SearchStop.GameStarted);

            // CloseLauncherOnGameStart: user opted to fully quit the
            // launcher once the game's running. Skip StartGameMonitor
            // (no point monitoring something we won't react to) and
            // call RequestHardExit so OnClosing doesn't divert us to
            // the system tray. The user reopens the launcher manually
            // after the game closes.
            if (_config.CloseLauncherOnGameStart)
            {
                DiagnosticLog.Write(
                    "CloseLauncherOnGameStart=true; launcher exiting now that the game has started.");
                RequestHardExit();
                return;
            }

            StartGameMonitor();
        }
        catch (FileNotFoundException)
        {
            // game .exe not found — offer to browse instead of an error
            RefreshIdlePanel();
            if (ThemedConfirmDialog.Ask(this,
                Strings.Get("DlgGameLaunchErrorTitle"),
                Strings.Get("DlgInvalidAoE3FolderBody"),
                Strings.Get("DlgChooseFolder"), Strings.Get("BtnCancel"), ConfirmTone.Caution))
                BrowseAoE3Button_Click(sender, e);
        }
        catch (Services.GameLaunchCancelledException cancelled)
        {
            // The user said No to the UAC prompt. That is a DECISION, and it used to be
            // reported as a red error dialog carrying the framework's raw message —
            // telling them something broke right after they chose that it shouldn't
            // happen. Nothing is running now, so this is the right moment to offer the
            // fix that removes the prompt for good.
            RefreshIdlePanel();
            SetStatus(Strings.Get("StatusGameLaunchCancelled"));
            if (!MaybeOfferCompatLayerFix(cancelled.ExePath))
                ShowAppToast(new Controls.AppToast.ToastOptions(
                    Controls.AppToast.ToastTone.Warn, Controls.AppToast.ToastIcon.Warn,
                    Strings.Get("ToastGameNotOpenedTitle"),
                    Strings.Get("ToastGameNotOpenedBody"),
                    Array.Empty<Controls.AppToast.ToastAction>(),
                    Cause: Services.ToastCause.Answer));
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgGameLaunchErrorTitle"),
                ex.Message,
                ConfirmTone.Caution);
        }
    }

    /// <summary>
    /// The exe whose launch had to elevate, parked until the game exits so the offer
    /// below never interrupts a game that is opening. Null when there's nothing pending.
    /// </summary>
    /// <summary>
    /// The backend turned this build away from multiplayer. Force a self-update check now and
    /// open the update dialog if there is one.
    ///
    /// <para><b>Forced, not the cached answer.</b> The ordinary check is throttled and gated on
    /// <c>CheckUpdatesOnStartup</c>, so a player who has that off — or who has been running for
    /// hours — would be told to update with nothing on screen offering to do it. This is the one
    /// moment where the check has to happen because the server just said so.</para>
    ///
    /// <para>If nothing turns up (the release is not published yet, or GitHub is unreachable),
    /// it stays quiet: MultiplayerTab has already told them, and a second "no update found"
    /// popup on top of that helps nobody.</para>
    /// </summary>
    private async void OnLauncherRefusedByServer(string minVersion)
    {
        DiagnosticLog.Write(
            $"Launcher refused by the backend (needs '{minVersion}') — forcing an update check.");
        try { await CheckForLauncherUpdateAsync(force: true); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"OnLauncherRefusedByServer: update check failed: {ex.Message}");
        }
    }

    private string? _pendingCompatLayerExe;

    /// <summary>
    /// Offers to undo the compatibility layer Windows pinned on the game executable.
    ///
    /// <para>That layer is what makes <c>CreateProcess</c> fail with
    /// <c>ERROR_ELEVATION_REQUIRED</c>, and it costs the player two things at once: a UAC
    /// prompt on every launch, and — invisibly — the explorer.exe re-parenting that keeps
    /// the game running when the launcher is force-closed. The launcher never wrote it
    /// (nothing here touches AppCompatFlags); Windows' Program Compatibility Assistant
    /// applies it on its own, which is why the value carries its <c>~</c> marker.</para>
    ///
    /// <para>Returns true when a dialog was shown. Entirely best-effort — this runs after
    /// a launch that already succeeded, and must never be able to disturb it.</para>
    /// </summary>
    private bool MaybeOfferCompatLayerFix(string exePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            if (_config.CompatLayerNoticeAcknowledged) return false;

            var layer = Services.AppCompatLayerService.Probe(exePath);
            if (layer == null)
            {
                // Elevation came from somewhere else (the exe's own manifest, a
                // machine-wide policy). Nothing we can offer to undo.
                DiagnosticLog.Write($"Elevation required for '{exePath}' but no compat layer is set.");
                return false;
            }

            var info = layer.Value;
            DiagnosticLog.Write(
                $"Compat layer on '{exePath}': '{info.RawValue}' (setByWindows={info.AppliedByWindows}, " +
                $"hkcu={info.InCurrentUserHive}, runAsAdmin={info.HasRunAsAdmin}).");

            var dialog = new CompatibilityLayerDialog(exePath, info) { Owner = this };
            bool remove = dialog.ShowDialog() == true;

            if (dialog.DontAskAgain)
            {
                _config.CompatLayerNoticeAcknowledged = true;
                _config.Save();
            }

            if (remove)
            {
                bool removed = Services.AppCompatLayerService.Remove(exePath);
                string key = removed ? "StatusCompatLayerRemoved" : "StatusCompatLayerRemoveFailed";
                SetStatus(Strings.Get(key));
                ShowAppToast(new Controls.AppToast.ToastOptions(
                    removed ? Controls.AppToast.ToastTone.Ok : Controls.AppToast.ToastTone.Warn,
                    removed ? Controls.AppToast.ToastIcon.Check : Controls.AppToast.ToastIcon.Warn,
                    Strings.Get(removed ? "ToastCompatRemovedTitle" : "ToastCompatFailedTitle"),
                    Strings.Get(removed ? "ToastCompatRemovedBody" : "ToastCompatFailedBody"),
                    Array.Empty<Controls.AppToast.ToastAction>(),
                    Cause: Services.ToastCause.Answer));
            }
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Compat layer notice failed (ignored): {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The process this launcher started, or -1 when unknown (elevated launch). Preferred
    /// over matching on the executable name, which is ambiguous — see
    /// <see cref="Services.GameLaunchResult.ProcessId"/>.
    /// </summary>
    private int _gameProcessId = -1;

    /// <summary>
    /// The game we started, or null when it's gone / we never got a pid. The caller then
    /// falls back to the by-name sweep.
    /// </summary>
    private Process? TryGetLaunchedGameProcess()
    {
        if (_gameProcessId <= 0) return null;
        try
        {
            var p = Process.GetProcessById(_gameProcessId);
            return p.HasExited ? null : p;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // The process is genuinely gone. Let the caller degrade to the name sweep.
            return null;
        }
        catch (Exception ex)
        {
            // Anything else (an access denial, a transient Win32 failure) is NOT evidence that
            // the game exited. We still have to answer null — there is no handle to hand back —
            // but this answer feeds the "the game closed by itself" warning, and a hiccup here
            // would accuse a healthy game of crashing and send the player to Verify/Repair. The
            // flag is what stops that; OnGameExited consumes it.
            _gameProcessQueryFailed = true;
            DiagnosticLog.Write($"Could not query the launched game (pid {_gameProcessId}): {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Set when <see cref="TryGetLaunchedGameProcess"/> failed for a reason that does NOT mean
    /// the process ended, so the crash warning can tell "it died" apart from "we couldn't look".
    /// </summary>
    private bool _gameProcessQueryFailed;

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        // The user asked for this, so the exit that follows must not be reported as the
        // game closing on its own.
        _stopRequestedByUser = true;

        // Stop the process we launched. Only when we don't have one do we fall back to
        // the by-name sweep, which cannot distinguish this mod's age3y.exe from the stock
        // game's and would close a copy the launcher never started.
        var launched = TryGetLaunchedGameProcess();
        if (launched != null)
        {
            using (launched) Services.GameProcessCloser.Stop(launched, reason: "the Stop button");
            OnGameExited();
            return;
        }

        if (_gameProcessId > 0)
        {
            // We had a pid and it's gone — the game already closed.
            OnGameExited();
            return;
        }

        var processes = Process.GetProcessesByName(GameProcessName());
        if (processes.Length == 0)
        {
            // Game already closed — update UI
            OnGameExited();
            return;
        }

        foreach (var p in processes)
            Services.GameProcessCloser.Stop(p, reason: "the Stop button (by-name sweep)");
        OnGameExited();
    }

    /// <summary>
    /// Starts a timer that polls every 2 seconds to detect when the game exits.
    /// </summary>
    private void StartGameMonitor()
    {
        _isGameRunning = true;
        UpdateGameUI();

        _gameMonitorTimer?.Stop();
        _gameMonitorTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _gameMonitorTimer.Tick += (_, _) =>
        {
            // Guarded: this fires on the UI thread every 2 s for the whole game
            // session. Process.GetProcessesByName can throw transiently
            // (InvalidOperationException/Win32Exception) and OnGameExited touches
            // UI — an unhandled throw here would kill the launcher WHILE the game
            // runs (the game is launched detached, so it survives). Dispose the
            // returned Process handles too, or they leak over a long session.
            try
            {
                bool running;
                if (_gameProcessId > 0)
                {
                    // Watch the process we started. By name, an unrelated AoE3 left open
                    // would keep this reading "still playing" long after our game closed,
                    // stranding the CTA on Stop.
                    var launched = TryGetLaunchedGameProcess();
                    running = launched != null;
                    launched?.Dispose();
                }
                else
                {
                    var processes = Process.GetProcessesByName(GameProcessName());
                    running = processes.Length > 0;
                    foreach (var p in processes) p.Dispose();
                }

                if (!running)
                {
                    OnGameExited();
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Game monitor tick failed (ignored): {ex.Message}");
            }
        };
        _gameMonitorTimer.Start();
        DiagnosticLog.Write("Game monitor started.");
    }

    /// <summary>
    /// Under this many seconds, "the game exited" means it failed to start rather than
    /// that someone played and quit. Generous on purpose: AoE3 shows its intro and menu
    /// well inside this window, so a genuine session never trips it.
    /// </summary>
    private const int GameInstantExitSeconds = 8;

    /// <summary>When the current game was launched, to tell a crash from a short session.</summary>
    private DateTime _gameStartedUtc;

    /// <summary>The exit about to happen was requested by the user, so it isn't a crash.</summary>
    private bool _stopRequestedByUser;

    /// <summary>The exit was deferred until the match result is sent — see OnClosing. Set once;
    /// the re-entrant close that follows must not defer a second time.</summary>
    private bool _closingAfterResult;

    private void OnGameExited()
    {
        // A pending automatic mod update waits 90 s after a game, so the player is not met by a
        // download the moment the match ends.
        if (_primaryAction == PrimaryAction.Update) ScheduleAutoUpdate(TimeSpan.FromSeconds(90));
        // Decide BEFORE clearing the launch bookkeeping below.
        bool diedOnItsOwn =
            !_stopRequestedByUser &&
            !_gameProcessQueryFailed &&
            _gameStartedUtc != default &&
            (DateTime.UtcNow - _gameStartedUtc) < TimeSpan.FromSeconds(GameInstantExitSeconds);
        // Same reason: the user-data learning below compares folder write times against it, and
        // the clear a few lines down would leave it reading `default`.
        var launchedAtUtc = _gameStartedUtc;

        _gameMonitorTimer?.Stop();
        _gameMonitorTimer = null;
        _isGameRunning = false;
        _gameProcessId = -1;
        _gameStartedUtc = default;
        _stopRequestedByUser = false;
        _gameProcessQueryFailed = false;
        UpdateGameUI();
        DiagnosticLog.Write("Game exited.");

        // Put the player's own folders back the moment the game closes. These used to be undone
        // only by App.OnStartup or by the NEXT launch of something else — and the launcher is
        // built to auto-start minimised and live in the tray, so "it heals on restart" could mean
        // days. In the meantime `My Games\Age of Empires 3` stays junctioned at the mod, and any
        // Age of Empires III opened outside the launcher writes its saves into the mod's folder.
        // Observed on a real machine, live for hours. Best-effort: a failure here must never
        // interfere with the exit bookkeeping above.
        try { Services.AoE3UserDataRedirect.EnsureDefault(); }
        catch (Exception ex) { DiagnosticLog.Write($"Restoring the user-data folder after exit failed: {ex.Message}"); }
        try { Services.AoE3SetupPathRedirect.EnsureDefault(); }
        catch (Exception ex) { DiagnosticLog.Write($"Restoring the setup path after exit failed: {ex.Message}"); }

        // Take the settings the player just used as the shared copy, so the next mod they open
        // starts where they left off. The profile is the one captured AT LAUNCH, not the one on
        // screen now: switching mods while the game runs is allowed, and reading the current one
        // would store these settings against a mod that was never played.
        //
        // Deliberately AFTER the redirect restore above, and that is safe: GameSettingsStore
        // resolves the profile through the mod's own UserDataFolder, never through the
        // `My Games\Age of Empires 3` junction, so it reads the same file whether the junction
        // is up or not. The reverse order — the WRITE side — does depend on the junction, which
        // is why the push stays the last step of GameLauncher.ApplyLaunchRedirects.
        var played = _settingsSyncProfile;
        _settingsSyncProfile = null;
        // The game has just told us where it keeps its data — take the answer before anything
        // else, so a mod whose folder name resembles nothing (and which name-matching therefore
        // cannot find) still gets its user-data features. Runs BEFORE the capture below, which
        // needs the folder to be resolved.
        if (played != null) LearnUserDataFolderFromLaunch(played, launchedAtUtc);
        if (played != null && _config.GetState(played.Id).SyncGameSettings)
        {
            try { Services.GameSettingsStore.CaptureFrom(played, _config); }
            catch (Exception ex) { DiagnosticLog.Write($"Capturing shared settings failed: {ex.Message}"); }
        }

        // The launch that just ended is where recording got enabled, and there was nowhere to say
        // so at the time. This is the first moment the launcher is back on screen.
        MaybeShowGameRecordingNotice();

        // Clean up after the recording we just caused. Off the UI thread because it enumerates a
        // folder, and passing the launch time protects the recording of the game that just ended —
        // multiplayer may still be reading it to work out who won.
        if (played != null)
        {
            var purgeProfile = played;
            var purgeFrom = launchedAtUtc == default ? DateTime.UtcNow : launchedAtUtc;
            var purge = _config.EnableGameRecording;
            _ = Task.Run(() =>
            {
                try
                {
                    var folder = Services.UserDataService.GetUserDataFolder(
                        Services.UserDataService.ResolveFolderName(purgeProfile, _config));
                    if (string.IsNullOrEmpty(folder)) return;

                    if (purge) Services.GameRecordingPurge.Run(folder!, purgeFrom);

                    // Keep the player's decks as they are RIGHT NOW, because this file is the
                    // only record of what was brought and it is mutable: opening this match in a
                    // month would otherwise show that month's cards. Not gated on recording —
                    // it costs one hash of a 23 KB file, and content addressing means an
                    // unchanged deck writes nothing at all.
                    Services.DeckSnapshotStore.Capture(folder, purgeProfile.Id, DateTime.UtcNow);
                }
                catch (Exception ex) { DiagnosticLog.Write($"Post-game cleanup failed: {ex.Message}"); }
            });
        }

        // Keep the end-of-match statistics the game just wrote, because the game will throw them
        // away. AoE3 records them into the AI's own memory file, and it zeroes the totals of every
        // game but the newest on the next rewrite — so the score, the resources and the shipment
        // count of the match that just ended exist on disk for exactly one launch. This is the
        // only moment they can be kept.
        //
        // Runs for every exit, not only a game with an AI: the launcher cannot know whether one
        // was in it, and with no AI there is simply no file and the read returns nothing. Off the
        // UI thread and after LearnUserDataFolderFromLaunch above, which is what makes the folder
        // resolvable on a mod's first ever launch.
        if (played != null)
        {
            var statsProfile = played;
            var capturedAt = DateTime.UtcNow;
            _ = Task.Run(() =>
            {
                try
                {
                    var folder = Services.UserDataService.GetUserDataFolder(
                        Services.UserDataService.ResolveFolderName(statsProfile, _config));
                    if (!string.IsNullOrEmpty(folder))
                        Services.AiGameStatsStore.Harvest(folder!, statsProfile.Id, capturedAt);

                    // The multiplayer profile shows these games too, and a window left open
                    // would otherwise keep what it read before this one.
                    Dispatcher.BeginInvoke(() => MultiplayerView.InvalidateLocalGames());
                }
                catch (Exception ex) { DiagnosticLog.Write($"AI game stats failed: {ex.Message}"); }
            });
        }

        // A game that dies seconds after launching didn't get played — it failed. Until
        // now that was indistinguishable from a normal session in the UI and left only a
        // bare "Game exited." in the log, which is how an engine-less Napoleonic Era
        // install could be launched over and over with the launcher reporting nothing at
        // all ("I press play and nothing happens").
        if (diedOnItsOwn) WarnGameClosedImmediately();

        OfferPendingCompatLayerFix();
    }

    /// <summary>
    /// If the launch that just ended had to elevate, offer to undo the compatibility layer
    /// behind it — now, with nothing running and the user back at the launcher.
    ///
    /// <para><b>Deliberately not at launch time:</b> a modal over a game that is opening steals
    /// focus and can knock AoE3 out of fullscreen.</para>
    ///
    /// <para>Its own method because there are two ways a game ends now. It used to be inline in
    /// the dashboard's exit handler, which meant a player who only ever launched from
    /// multiplayer could not reach it at all — so they paid the UAC prompt on every launch, and
    /// silently lost the re-parenting and the exit watcher along with it, with nothing on screen
    /// ever mentioning that a one-click fix existed.</para>
    ///
    /// <para>Consumes the pending exe, so it is safe to call from both and fires once.</para>
    /// </summary>
    private void OfferPendingCompatLayerFix()
    {
        var pending = _pendingCompatLayerExe;
        _pendingCompatLayerExe = null;
        if (pending != null) MaybeOfferCompatLayerFix(pending);
    }

    /// <summary>
    /// Works out a mod's <c>My Games</c> folder from the session that just ended, for the case
    /// name-matching cannot cover: a mod whose folder is named nothing like the mod.
    ///
    /// <para>The game has just written to its own folder, so the one touched during the session is
    /// the answer — no guessing, no manifest field, and nothing asked of the player or the mod's
    /// author. That is what makes the user-data features work for mods that do not exist yet.</para>
    ///
    /// <para>Applies the same guards as name discovery (never the vanilla folder, never one
    /// another mod owns, must look like AoE3 data) and skips a <see cref="ModProfile.UserDataRedirect"/>
    /// mod outright: for those the standard folder is junctioned at the mod's, so "what did the
    /// game write to" answers with the junction rather than the real destination.</para>
    /// </summary>
    private void LearnUserDataFolderFromLaunch(ModProfile profile, DateTime launchedAtUtc)
    {
        try
        {
            if (profile.UserDataRedirect) return;
            if (launchedAtUtc == default) return;
            // Already known — declared, remembered, or matched by name.
            if (!string.IsNullOrWhiteSpace(Services.UserDataService.ResolveFolderName(profile, _config)))
                return;

            var claimed = Services.UserDataService.ClaimedFolderNames(_config, profile.Id);
            var since = launchedAtUtc;
            string? best = null;

            foreach (var candidate in Services.UserDataService.EnumerateUserDataCandidates())
            {
                if (!candidate.LooksLikeAoE3Data) continue;
                if (claimed.Contains(candidate.Name)) continue;

                var folder = Services.UserDataService.GetUserDataFolder(candidate.Name);
                if (folder == null || !System.IO.Directory.Exists(folder)) continue;
                if (System.IO.Directory.GetLastWriteTimeUtc(folder) < since) continue;

                // Two folders written during one session can't be told apart, and picking either
                // could put this mod's settings in another mod's profile. Refuse instead.
                if (best != null) return;
                best = candidate.Name;
            }

            if (best == null) return;
            Services.UserDataService.RememberFolderName(profile.Id, best, _config);
            DiagnosticLog.Write(
                $"User data: learned folder '{best}' for '{profile.Id}' from the session that just ended.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Learning the user-data folder failed (ignored): {ex.Message}");
        }
    }

    /// <summary>
    /// Tells the user the game shut itself down right after starting, and points at the
    /// tool that usually explains it. Best-effort — this runs from the monitor tick.
    ///
    /// <para>The advice is chosen from what the launcher can actually establish. It used to
    /// assert that this "usually means files are missing" and send everybody to
    /// Verify/Repair — including users whose install the launcher had just swept and found
    /// complete. Telling somebody to re-verify twenty thousand intact files is worse than
    /// saying nothing: it costs them an evening and it buries the real cause.</para>
    /// </summary>
    private void WarnGameClosedImmediately()
    {
        try
        {
            DiagnosticLog.Write(
                $"Game closed within {GameInstantExitSeconds}s of launching — reporting a failed start.");
            SetStatus(Strings.Get("StatusGameClosedImmediately"));
            _ = ShowGameClosedImmediatelyToastAsync(_updateService?.InstallPath);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Immediate-exit notice failed (ignored): {ex.Message}");
        }
    }

    /// <summary>
    /// Sweeps the install off the UI thread, then shows the notice worded for what that
    /// sweep found. A sweep that cannot answer falls back to the original wording, so an
    /// install with no per-file hashes behaves exactly as before.
    /// </summary>
    private async Task ShowGameClosedImmediatelyToastAsync(string? installPath)
    {
        int? missing = null;
        try
        {
            missing = await Task.Run(() => Services.InstallSnapshot.CountMissingFiles(installPath));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Immediate-exit integrity probe failed (ignored): {ex.Message}");
        }

        DiagnosticLog.Write(missing.HasValue
            ? $"Immediate-exit notice: {missing.Value} manifest-tracked file(s) missing."
            : "Immediate-exit notice: install integrity unknown — keeping the generic advice.");

        try
        {
            // Verify is offered only where it can help: not with every file in its place, nor for
            // the stock game, whose files are not the launcher's.
            var mod = _updateService?.Profile;
            var verify = missing != 0 && mod is { IsStockGame: false };
            ShowAppToast(new Controls.AppToast.ToastOptions(
                Controls.AppToast.ToastTone.Warn, Controls.AppToast.ToastIcon.Warn,
                Strings.Get("ToastGameClosedTitle"),
                Strings.Get(missing == 0
                    ? "ToastGameClosedImmediatelyBodyFilesOk"
                    : "ToastGameClosedImmediatelyBody"),
                !verify ? Array.Empty<Controls.AppToast.ToastAction>() : new[]
                {
                    new Controls.AppToast.ToastAction(Strings.Get("ToastVerify"), Controls.AppToast.ToastButton.Action, () =>
                    {
                        if (!string.Equals(_updateService?.Profile.Id, mod!.Id, StringComparison.OrdinalIgnoreCase)) return;
                        BringToForeground();
                        SwitchTopTab(TopTab.Mods);
                        VerifyButton_Click(this, new RoutedEventArgs());
                    }),
                },
                // The answer to the PLAY the player just pressed.
                Cause: Services.ToastCause.Answer,
                ModId: mod?.Id));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Immediate-exit toast failed (ignored): {ex.Message}");
        }
    }

    /// <summary>
    /// The mod whose game is running, remembered from the launch so its settings can be captured
    /// when it exits. See <see cref="OnGameExited"/> for why the displayed mod won't do.
    /// </summary>
    private ModProfile? _settingsSyncProfile;

    /// <summary>
    /// Possible meanings the primary sidebar button can take depending on
    /// whether the active mod is installed, has updates, the game is
    /// running, etc. The button itself is always <c>PlayButton</c> in
    /// XAML — its content/color/handler all flip via
    /// <see cref="SetPrimaryAction"/>.
    /// </summary>
    private enum PrimaryAction { Hidden, Install, Play, Update, Stop }

    private PrimaryAction _primaryAction = PrimaryAction.Hidden;

    /// <summary>
    /// Switches the sidebar's big primary button into a given mode. Each
    /// mode picks its own label, background color, and enabled state. The
    /// click dispatcher in <see cref="PlayButton_Click"/> reads this back
    /// to know which flow to invoke.
    /// </summary>
    private void SetPrimaryAction(PrimaryAction action, bool enabled = true)
    {
        // While the game runs the primary CTA IS Stop — the rule UpdateGameUI already
        // encodes, enforced here because this is the one place nobody can bypass.
        //
        // It has to be enforced, not assumed: ApplyCheckResult sets Play/Update without
        // consulting _isGameRunning, and a WolPatcher check goes to the network, so its
        // result routinely lands a second AFTER the launch. The Play branch below then
        // wrote a DISABLED "PLAYING…" and — the real damage — left _primaryAction on Play,
        // making `case PrimaryAction.Stop` in the dispatcher unreachable. Since the actual
        // StopButton is Collapsed inside the Collapsed LegacyPlayContent, that stranded the
        // user with a running game and no way to close it (reported for Wars of Liberty).
        //
        // Update is coerced too: its handler opens with EnsureGameNotRunning(), which asks
        // to close the game anyway, so offering Stop directly is the same thing minus a
        // step. Install and Hidden are left alone — they can't legitimately co-occur with a
        // running game, and forcing them would mask a real state bug instead of fixing one.
        if (_isGameRunning && (action == PrimaryAction.Play || action == PrimaryAction.Update))
            action = PrimaryAction.Stop;

        _primaryAction = action;
        var profile = _updateService.Profile;
        var accent = SafeBrush(profile.AccentColor, "#c8102e");

        switch (action)
        {
            case PrimaryAction.Install:
                ActionPanelControl.PlayButtonText.Text = Strings.Get("BtnInstall");
                ActionPanelControl.PlayButton.Background = accent;
                ActionPanelControl.PlayButton.Visibility = Visibility.Visible;
                ActionPanelControl.PlayButton.IsEnabled = enabled;
                break;
            case PrimaryAction.Play:
                // The _isGameRunning arms are dead now that the coercion above turns Play
                // into Stop while the game runs — kept as belt-and-braces so a future
                // caller that somehow reaches here can't paint an enabled PLAY over a
                // running game. "BtnPlaying" is unreachable for the same reason.
                ActionPanelControl.PlayButtonText.Text = _isGameRunning
                    ? Strings.Get("BtnPlaying")
                    : Strings.Get("BtnPlay");
                ActionPanelControl.PlayButton.Background = accent;
                ActionPanelControl.PlayButton.Visibility = Visibility.Visible;
                ActionPanelControl.PlayButton.IsEnabled = enabled && !_isGameRunning;
                break;
            case PrimaryAction.Update:
                ActionPanelControl.PlayButtonText.Text = Strings.Get("BtnUpdate");
                ActionPanelControl.PlayButton.Background = Brush("#d4a04a");
                ActionPanelControl.PlayButton.Visibility = Visibility.Visible;
                ActionPanelControl.PlayButton.IsEnabled = enabled;
                break;
            case PrimaryAction.Stop:
                ActionPanelControl.PlayButtonText.Text = Strings.Get("BtnStop");
                ActionPanelControl.PlayButton.Background = Brush("#8b0000");
                ActionPanelControl.PlayButton.Visibility = Visibility.Visible;
                ActionPanelControl.PlayButton.IsEnabled = enabled;
                break;
            case PrimaryAction.Hidden:
                ActionPanelControl.PlayButton.Visibility = Visibility.Collapsed;
                break;
        }

        // Mirror the primary action into the visible cinema dashboard
        // PLAY button. The Dashboard button has its own style
        // (LibraryPrimaryButton, the mod's colour) so we don't repaint Background;
        // only the label text + IsEnabled need to follow the legacy
        // ActionPanel button's state. Visibility is locked Visible
        // because the cinema layout treats PLAY as the permanent
        // hero CTA — Hidden actions become Disabled instead so the
        // button still anchors the layout.
        if (DashboardPlayButton != null && DashboardPlayButtonText != null)
        {
            DashboardPlayButtonText.Text = LibraryCaption(action) ?? ActionPanelControl.PlayButtonText.Text;
            ScheduleLibraryRefresh();
            // Dynamic tooltip: explain what the primary action does in its CURRENT
            // state (Play vs Install vs Update vs Stop), so a newcomer knows what
            // the big button will do before clicking it. Localized per action.
            DashboardPlayButton.ToolTip = action switch
            {
                PrimaryAction.Install => TooltipHelper.Wrap(Strings.Get("TipCtaInstall")),
                PrimaryAction.Play => TooltipHelper.Wrap(Strings.Get("TipCtaPlay")),
                PrimaryAction.Update => TooltipHelper.Wrap(Strings.Get("TipCtaUpdate")),
                PrimaryAction.Stop => TooltipHelper.Wrap(Strings.Get("TipCtaStop")),
                _ => null,
            };
            // The ENABLED state is owned by RefreshOperationGate (displayed-vs-operating), so
            // a background op on another mod doesn't wrongly disable this mod's CTA.
            RefreshOperationGate();
        }
    }

    /// <summary>
    /// Updates button states and status text based on whether the game is
    /// running. With the unified primary button, this just flips between
    /// Stop (when running) and re-applies whatever was set before
    /// (when not running) by re-running the post-CheckAsync logic.
    /// </summary>
    private void UpdateGameUI()
    {
        if (_isGameRunning)
        {
            SetPrimaryAction(PrimaryAction.Stop);
            // The mod that was LAUNCHED, not the one on screen: the player may have switched
            // mods in the launcher since. Unknown only for a game this launcher did not start.
            SetStatus(Strings.Format("StatusPlaying", (_settingsSyncProfile ?? _updateService.Profile).DisplayName));
        }
        else
        {
            // Restore the appropriate action based on install state. If a
            // CheckAsync hasn't run yet we default to Play (the mod must
            // have been installed for the user to have launched it).
            SetPrimaryAction(_modIsInstalled ? PrimaryAction.Play : PrimaryAction.Install);
            if (!_isBusy)
                SetStatus(Strings.Get("StatusGameClosed"));
        }
    }

    // ------------------------------------------------------------------------
    // Offline mode (observed connectivity — Services/ConnectivityState)
    // ------------------------------------------------------------------------

    /// <summary>
    /// Fired (possibly off the UI thread) when the app-wide offline state flips.
    /// Marshals to the dispatcher and re-applies the offline UI.
    /// </summary>
    private void OnConnectivityChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnConnectivityChanged));
            return;
        }
        bool offline = ConnectivityState.IsOffline;
        ApplyOfflineModeUi(offline);
        // Back online after a self-update check that got no answer: ask again, now. Without this
        // the next question came from a 5-minute timer at best. ETag-conditional (not forced),
        // never on top of a check already running — that check's own success is very often what
        // raised this edge — and only when startup checks are allowed at all.
        if (!offline && _lastLauncherCheckFailed && !_launcherCheckInFlight && _config.CheckUpdatesOnStartup)
        {
            DiagnosticLog.Write("Launcher self-update: back online after a check that got no answer - asking again.");
            _ = CheckForLauncherUpdateAsync();
        }
        // Bell item on the connectivity flip. RaiseConnectivity dedups consecutive
        // same-state so a flaky network doesn't spam the history. This only fires from
        // an actual OfflineChanged transition (never the initial online state).
        _notifications.RaiseConnectivity(
            offline,
            NoticeText.Of(offline ? "NotifOfflineTitle" : "NotifOnlineTitle"),
            NoticeText.Of(offline ? "NotifOfflineBody" : "NotifOnlineBody"));
    }

    /// <summary>
    /// The account menu: who you are, then Profile and Sign out.
    ///
    /// <para>It is not decoration — dropping the Multiplayer tab's account row took its
    /// "Sign out" link with it, so without this menu signing out would be unreachable.
    /// Both items delegate to <c>MultiplayerTab</c>: sign-out has to clear the cached
    /// rating as well, or the next person to sign in on this machine sees the previous
    /// player's.</para>
    ///
    /// <para>⚠ A HAND-BUILT popup, which reverses the comment this method used to carry.
    /// That one chose a <see cref="ContextMenu"/> "on purpose — it captures input and
    /// auto-dismisses reliably, which is exactly the behaviour the hand-built chrome
    /// popups need ChromePopups to coordinate for them". True, and that coordination now
    /// exists and is proven at three call sites. What the comment left out is the price
    /// it was paying: <b>there is no implicit ContextMenu or MenuItem style anywhere in
    /// this application</b> — the only ones live inside the gear menu's own per-instance
    /// ContextMenu.Resources and are unreachable from here — so that menu rendered as a
    /// WHITE OS MENU hanging off a near-black bar. This is the fourth menu of this header
    /// and it wears the header's recipe.</para>
    ///
    /// <para>No gold caption line, unlike its siblings' "AOE3 LAUNCHER" / "CAMBIAR
    /// JUEGO". That line exists to say what the menu is OF, and here the identity header
    /// says it — the gold is reserved for exactly that job, so omitting it follows the
    /// rule rather than skipping it.</para>
    /// </summary>
    private void AccountButton_Click(object sender, RoutedEventArgs e)
    {
        // Toggle — the field-based model, NOT ChromePopups.ConsumeToggleOff. A
        // StaysOpen=false popup auto-dismisses on the mouse-down that re-clicks its own
        // opener, so by Click time it is gone and a naive "open on click" reopens it;
        // ConsumeToggleOff answers that with a 300 ms guess that already failed once
        // ("solo se vuelve a abrir"). The Closed handler below clears the field DEFERRED
        // at Background priority — Input beats Background — so a re-click lands here.
        if (_accountPopup != null)
        {
            _accountPopup.IsOpen = false; // the Closed handler clears the field
            return;
        }

        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = AccountButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
        };

        // The header's two-tone rim: a bright 2 px inner line inside a 1 px near-black
        // outer band, so the card cuts itself out of any backdrop.
        var border = new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("ChromePopupBg"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("MenuBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupInner"),
            Padding = new Thickness(6),
            MinWidth = 260,
            MaxWidth = 320,
        };

        // Shadow on the OUTER band so it skirts the whole composite rim; on the inner
        // Border it would be clipped behind the black band.
        var rim = new System.Windows.Controls.Border
        {
            Background = (System.Windows.Media.Brush)FindResource("MenuBorderOuter"),
            CornerRadius = (CornerRadius)FindResource("RadiusPopupOuter"),
            Padding = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 4,
                Color = System.Windows.Media.Colors.Black,
                Opacity = 0.6,
            },
        };

        var content = new System.Windows.Controls.StackPanel();
        border.Child = content;
        rim.Child = border;
        // Required: a popup lives in its own HwndSource, so without this its text neither
        // follows UiScale nor keeps the crispness the rest of the window has.
        ApplyPopupScale(rim);
        popup.Child = rim;

        // Right-aligned under the block, which sits at the far right of the nav row —
        // left-aligned it would hang off the edge of the window. Computed in Opened
        // because the card is content-sized, the way the MODS switcher centres itself.
        popup.Opened += (_, _) =>
            popup.HorizontalOffset =
                AccountButton.ActualWidth - rim.ActualWidth * UiScale.Current;

        content.Children.Add(BuildAccountMenuHeader());
        content.Children.Add(BuildSettingsDivider());
        if (MultiplayerView.BuildAccountBadgeCard() is { } badgeCard)
        {
            content.Children.Add(badgeCard);
            content.Children.Add(BuildSettingsDivider());
        }

        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("MpAccountMenuProfile"),
            click: () =>
            {
                popup.IsOpen = false;
                MultiplayerView.OpenProfileWindow();
            }));

        // The same window on its medals, of the game with the most (design 159).
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("MpAccountMenuMedals"),
            click: () =>
            {
                popup.IsOpen = false;
                MultiplayerView.ShowAchievements(null);
            }));

        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("BrandMenuLauncherSettings"),
            click: () =>
            {
                popup.IsOpen = false;
                LauncherSettingsButton_Click(this, new RoutedEventArgs());
            }));

        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("MpTeamsButton"),
            aux: MultiplayerView.TeamInviteCount > 0 ? MultiplayerView.TeamInviteCount.ToString() : null,
            click: () =>
            {
                popup.IsOpen = false;
                _ = MultiplayerView.OpenMyTeamsAsync();
            }));

        // Only while there are friends to be hidden from: it says what it is now, and one press
        // changes it, with a card that says who sees the player anyway.
        if (MultiplayerView.Social is { } social)
            content.Children.Add(BuildSettingsRow(
                label: Strings.Get("FrAppearOffline"),
                aux: Strings.Get(social.Settings.AppearOffline == true ? "FrOn" : "FrOff"),
                click: () =>
                {
                    popup.IsOpen = false;
                    _ = MultiplayerView.ToggleAppearOfflineAsync();
                }));

        // The rank guide, on the tab of the badge this block wears (53b rule 1). A ROW and not
        // a click on the 18-px badge itself: the block's click is this menu, and a second
        // target inside it would be too small to aim at and would split one control in two.
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("MpGuideLink"),
            click: () =>
            {
                popup.IsOpen = false;
                SwitchTopTab(TopTab.Multiplayer);
                MultiplayerView.ShowRankGuide(initial: _accountBadgeKind);
            }));

        // Last and apart, and it says what else it does: signing out leaves the room.
        content.Children.Add(BuildSettingsDivider());
        content.Children.Add(BuildSettingsRow(
            label: Strings.Get("MpAccountMenuSignOut"),
            destructive: true,
            tooltip: MultiplayerView.CurrentRoomTitle is { } room
                ? Strings.Format("MpAccountSignOutRoom", room) : null,
            click: () =>
            {
                popup.IsOpen = false;
                MultiplayerView.SignOut();
            }));

        _accountPopup = popup;
        popup.Closed += (_, _) =>
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    if (ReferenceEquals(_accountPopup, popup))
                        _accountPopup = null;
                }));

        // Single-open invariant across the header's menus + close-on-dialog-open.
        Controls.ChromePopups.Track(popup, AccountButton);
        popup.IsOpen = true;
    }

    /// <summary>
    /// The identity block at the top of the account menu.
    ///
    /// <para>⚠ Every value is READ OFF THE ACCOUNT BUTTON ITSELF — its name, its rating
    /// and its avatar brush, which is already frozen and so is safe to share between
    /// elements. No plumbing, no refetch, and it cannot contradict the block the user
    /// just clicked.</para>
    ///
    /// <para>The rating line is OMITTED when there is none rather than drawn empty. That
    /// is the ordinary state and not an edge case: the standing is fetched once per
    /// session from a rate-limited endpoint, so a launcher that has just signed in has
    /// no number yet.</para>
    /// </summary>
    private FrameworkElement BuildAccountMenuHeader()
    {
        var grid = new System.Windows.Controls.Grid { Margin = new Thickness(10, 8, 10, 8) };
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        {
            Width = GridLength.Auto,
        });
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });

        var disc = new System.Windows.Controls.Grid
        {
            Width = 32,
            Height = 32,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        disc.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Fill = AccountAvatarEllipse.Fill,
        });
        // The monogram only when there is no photo over it. The nav block stacks the two
        // unconditionally; here the letter would sit ON the picture.
        if (AccountAvatarEllipse.Fill is not System.Windows.Media.ImageBrush)
        {
            disc.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = AccountAvatarInitial.Text,
                Foreground = System.Windows.Media.Brushes.White,
                FontFamily = (System.Windows.Media.FontFamily)FindResource("BodyFont"),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        System.Windows.Controls.Grid.SetColumn(disc, 0);
        grid.Children.Add(disc);

        var lines = new System.Windows.Controls.StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        lines.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = AccountName.Text,
            Foreground = (System.Windows.Media.Brush)FindResource("UiTitleText"),
            FontFamily = (System.Windows.Media.FontFamily)FindResource("BodyFont"),
            FontSize = (double)FindResource("SetRowTitleSize"),
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        // From the FIELD SetAccountChip stores, so the menu never depends on how the block
        // under the name happens to be laid out.
        if (!string.IsNullOrWhiteSpace(_accountEloLine))
        {
            lines.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = _accountEloLine,
                Foreground = (System.Windows.Media.Brush)FindResource("WindowMuted"),
                FontFamily = (System.Windows.Media.FontFamily)FindResource("BodyFont"),
                FontSize = (double)FindResource("SetControlSize"),
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        System.Windows.Controls.Grid.SetColumn(lines, 1);
        grid.Children.Add(lines);
        return grid;
    }

    /// <summary>
    /// Paints the title-bar account cluster from the multiplayer session, or hides it
    /// when signed out. Pushed by <c>MultiplayerTab</c> — the session and the
    /// once-per-session rating cache both live there, and re-fetching either here would
    /// spend a rate-limited request to obtain a second copy of what it already knows.
    /// </summary>
    /// <summary>The account block's rank badge: small, it sits on the edge of a 26-px avatar in a
    /// 54-px nav row.</summary>
    private const double AccountFaceSize = 26;
    private static readonly double AccountBadgeWidth = Services.Multiplayer.RankBadgeArt.WidthOn(AccountFaceSize);

    /// <summary>The kind of badge the account block wears, so the menu's "How ranks work" opens
    /// the guide on that badge's tab (docs/design/design_guia_rangos_equipos, 53b rule 1).</summary>
    private Services.Multiplayer.BadgeKind _accountBadgeKind = Services.Multiplayer.BadgeKind.Solo;

    /// <summary>What the account badge was last built from — see <see cref="SetAccountChip"/>.</summary>
    private Services.Multiplayer.AccountBadgeKey? _accountBadgeKey;

    internal void SetAccountChip(string? login, string? avatarUrl, string? elo,
        Services.Multiplayer.ShownBadge? shown = null)
    {
        if (AccountButton == null) return;
        _accountEloLine = string.IsNullOrWhiteSpace(elo) ? null : elo;
        _accountBadgeKind = shown?.Kind ?? Services.Multiplayer.BadgeKind.Solo;

        // The rank badge on the avatar's edge: the one the player CHOSE (design handoff 51c) —
        // one shield or two. Only when it is known — not knowing is not Discovery. The click
        // still opens the account menu; the badge adds no target.
        if (AccountRankHost != null)
        {
            if (shown is { } b)
            {
                // Rebuilt only when what it draws changes. Every session pass re-pushes the chip,
                // and each push built a NEW animated badge with its own clocks for the same badge.
                var key = new Services.Multiplayer.AccountBadgeKey(b, login ?? "me", Controls.RankBadge.ReducedEffects);
                if (AccountRankHost.Content == null || _accountBadgeKey != key)
                {
                    var badge = Controls.RankBadge.BuildFor(b, AccountBadgeWidth, login ?? "me");
                    badge.IsHitTestVisible = false;
                    AccountRankHost.Content = badge;
                    Controls.RankedFace.Mount(AccountRankHost, AccountFaceSize, AccountBadgeWidth, b.Kind);
                    _accountBadgeKey = key;
                }
                AccountRankHost.Visibility = Visibility.Visible;
            }
            else
            {
                AccountRankHost.Content = null;
                _accountBadgeKey = null;
                AccountRankHost.Visibility = Visibility.Collapsed;
            }
            AccountFace.Width = shown is { } worn ? Controls.RankedFace.WidthOf(AccountFaceSize, AccountBadgeWidth, worn.Kind) : AccountFaceSize;
            AccountFace.Margin = new Thickness(0, 0, Controls.RankedFace.GapAfter(shown, AccountBadgeWidth, 10), 0);
        }

        if (string.IsNullOrWhiteSpace(login))
        {
            AccountButton.Visibility = Visibility.Collapsed;
            SignInChip.Content = Strings.Get("NavSignIn");
            SignInChip.Visibility = Visibility.Visible;
            RefreshChromeDivider();
            return;
        }
        SignInChip.Visibility = Visibility.Collapsed;

        AccountName.Text = login;
        AccountAvatarInitial.Text = login.Substring(0, 1).ToUpperInvariant();
        RefreshAccountChipLayout();

        // The monogram stays underneath, so a download that fails or never finishes
        // leaves a readable initial rather than an empty disc.
        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            try
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(avatarUrl);
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.EndInit();
                var brush = new System.Windows.Media.ImageBrush(bmp)
                {
                    Stretch = System.Windows.Media.Stretch.UniformToFill,
                };
                if (brush.CanFreeze) brush.Freeze();
                AccountAvatarEllipse.Fill = brush;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Account avatar load failed: {ex.Message}");
            }
        }

        AccountButton.Visibility = Visibility.Visible;
        RefreshChromeDivider();
    }

    /// <summary>
    /// Paints the title-bar connection chip, or hides it when <paramref name="status"/>
    /// is null.
    ///
    /// <para>Called by <c>MultiplayerTab</c> from its existing Radmin poll rather than
    /// probing anything here: that poll already owns the state, already throttles
    /// itself, and already logs transitions, so a second probe would just be a second
    /// answer to disagree with. This method only renders.</para>
    ///
    /// <para>The Radmin IP is not passed in: the capsule does not draw it (design handoff turn
    /// 36), and the Connected ▾ dropdown resolves it when it opens.</para>
    /// </summary>
    private bool _radminOutOfNetwork;
    private bool _previewOutOfNetwork;

    internal void SetConnectionChip(string? status, bool outOfNetwork = false)
    {
        if (ConnectionChip == null) return;
        _radminOutOfNetwork = outOfNetwork || _previewOutOfNetwork;

        if (string.IsNullOrWhiteSpace(status))
        {
            ConnectionChip.Visibility = Visibility.Collapsed;
            if (_connectionPopup != null) _connectionPopup.IsOpen = false;
            RefreshChromeDivider();
            return;
        }

        ConnectionChipStatus.Text = _radminOutOfNetwork ? Strings.Get("MpChipNoNetwork") : status;
        // Design 79h: Radmin is open and the player is not on the network, which reads as
        // "connected" and is not. The same amber while the server does not answer: green under
        // "Reconnecting" said two things at once. Local values, set both ways, so one state cannot stick.
        if (_radminOutOfNetwork || status == Strings.Get("MpChipReconnecting"))
        {
            ConnectionChip.Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(0x24, 0xF4, 0x90, 0x0C));
            ConnectionChip.BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(0x80, 0xF4, 0x90, 0x0C));
            ConnectionChipDot.Fill = (System.Windows.Media.Brush)FindResource("WindowNoticeDot");
            ConnectionChipStatus.Foreground = (System.Windows.Media.Brush)FindResource("WindowNoticeTitle");
        }
        else
        {
            ConnectionChip.SetResourceReference(BackgroundProperty, "ChromeConnectedBg");
            ConnectionChip.SetResourceReference(BorderBrushProperty, "ChromeConnectedRim");
            ConnectionChipDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "MpOk");
            ConnectionChipStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ChromeConnectedText");
        }
        // The capsule's tooltip names the MENU, the way the account button's does. Rebuilt only
        // when its text changes: this runs on every Radmin tick, and a new ToolTip each time was
        // an allocation per tick for a string that never moves.
        var tip = Strings.Get("MpChipMenuTooltip");
        if (!string.Equals(tip, _connectionChipTip, StringComparison.Ordinal))
        {
            _connectionChipTip = tip;
            ConnectionChip.ToolTip = TooltipHelper.Wrap(tip);
        }
        ConnectionChip.Visibility = Visibility.Visible;
        // The capsule is one of the two halves the divider separates, so it decides
        // the divider's fate together with the account block.
        RefreshChromeDivider();
    }

    /// <summary>
    /// Record, once per launch, what scaling this machine is actually rendering at.
    ///
    /// <para>The log said nothing about DPI, so a "the text looks low-resolution" report
    /// could not be told apart from the two things that produce it. The discriminator is
    /// here: <see cref="VisualTreeHelper.GetDpi"/> reports what WPF is rendering AT, and
    /// Windows reports what the desktop is scaled TO. When the two agree, the app is
    /// DPI-aware and any softness is the type scale. When WPF says 1.0 on a scaled
    /// desktop, the process lost its PerMonitorV2 manifest and Windows is bitmap-
    /// stretching the whole window — which looks exactly like a low-resolution render,
    /// because it is one.</para>
    ///
    /// <para>Called from Loaded, not the constructor: the window needs an HWND before it
    /// can be asked which monitor it is on. Whole thing is best-effort — a diagnostic may
    /// never be the reason a launch fails.</para>
    /// </summary>
    private void LogDisplayScaling()
    {
        try
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            DiagnosticLog.Write(
                $"Display: WPF renders at {dpi.DpiScaleX:0.###}x ({dpi.PixelsPerInchX:0.#} dpi), " +
                $"window {ActualWidth:0}x{ActualHeight:0} DIP, " +
                $"desktop {SystemParameters.PrimaryScreenWidth:0}x{SystemParameters.PrimaryScreenHeight:0} DIP. " +
                $"A scale of 1.0 on a scaled desktop means the DPI manifest did not take " +
                $"effect and Windows is stretching the window.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Display scaling probe failed: {ex.Message}");
        }
    }

    /// <summary>
    /// The 1px rule between the connection capsule and the account block, shown only
    /// when there is something on BOTH sides of it.
    ///
    /// <para>Signed out — on Library or Workshop before multiplayer reports a user —
    /// the capsule and the account block both collapse, and a divider left standing in
    /// an otherwise empty row reads as a rendering glitch rather than as a separator.
    /// Every writer of either neighbour calls this.</para>
    /// </summary>
    private void RefreshChromeDivider()
    {
        if (ChromeDivider == null) return;
        bool both = ConnectionChip?.Visibility == Visibility.Visible
                    && AccountButton?.Visibility == Visibility.Visible;
        ChromeDivider.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Reflects the observed offline state across the UI: shows the title-bar chip
    /// and greys out the controls that REQUIRE internet (self-update pill, Workshop
    /// catalog refresh, multiplayer). PLAY and local actions (open folder, logs)
    /// stay enabled — installed mods remain playable offline. The update CTA isn't
    /// touched here: offline, CheckAsync degrades to no-pending so it never renders
    /// (see ApplyCheckResult), and SetBusy owns the Update button's enabled state.
    /// </summary>
    private void ApplyOfflineModeUi(bool offline)
    {
        if (OfflineChip != null)
        {
            OfflineChip.Content = Strings.Get("OfflineChip");
            OfflineChip.ToolTip = Strings.Get("OfflineChipTooltip");
            OfflineChip.Visibility = offline ? Visibility.Visible : Visibility.Collapsed;
        }

        // The self-update pill points at a download that needs the network — hidden while
        // offline, and BACK when the network returns if the update is still pending. It used to
        // be hidden and never re-shown, which lifted the multiplayer gate (it follows the pill)
        // for the rest of the session after any short offline spell.
        if (LauncherUpdatePill != null)
            LauncherUpdatePill.Visibility = Services.LauncherUpdateGate.PillShown(offline, _pendingLauncherUpdate)
                ? Visibility.Visible
                : Visibility.Collapsed;
        RefreshPillPulse();
        ApplyMultiplayerUpdateGate();

        // Delegate to the views that own their own online-only controls. Strings are
        // passed in (ModsBrowser doesn't import the Localization layer).
        string needNet = Strings.Get("OfflineNeedsInternet");
        ModsBrowserView?.SetOfflineMode(offline, needNet);
        MultiplayerView?.SetOfflineMode(offline, needNet, Strings.Get("MpOfflineNotice"));
    }

    /// <summary>
    /// The offline chip is a retry affordance: an explicit click re-probes the
    /// network (self-update check + active-mod check), which reports success on
    /// reconnect and clears the chip — so the user doesn't have to wait for the
    /// periodic refresh / window-focus re-check.
    /// </summary>
    private async void OfflineChip_Click(object sender, RoutedEventArgs e)
    {
        OfflineChip.IsEnabled = false;
        OfflineChip.Content = Strings.Get("OfflineChipChecking");
        try
        {
            // Self-update always hits GitHub (mod-mechanism independent) and reports
            // connectivity; the active-mod check refreshes its state too.
            await Task.WhenAll(CheckForLauncherUpdateAsync(), CheckAsync());
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Offline chip retry failed: {ex.Message}");
        }
        finally
        {
            OfflineChip.IsEnabled = true;
            OfflineChip.Content = Strings.Get("OfflineChip");
        }
    }

    private void SignInChip_Click(object sender, RoutedEventArgs e)
    {
        SwitchTopTab(TopTab.Multiplayer);
        MultiplayerView.RequestSignIn();
    }

    // ------------------------------------------------------------------------
    // UI helpers
    // ------------------------------------------------------------------------

    /// <summary>
    /// The last message handed to <see cref="SetStatus"/>, shown on the dashboard's progress strip
    /// while it is idle.
    ///
    /// <para><b>Why this field has to exist.</b> <see cref="SetStatus"/> writes into
    /// <c>MainTabsControl.StatusText</c>, which lives inside the <c>LegacyPlayContent</c> grid —
    /// <c>Visibility="Collapsed"</c>. Nothing read it back, so all 84 call sites were painting into
    /// a subtree the user cannot see: every localized status the launcher has
    /// (<c>StatusInstallBaseMissing</c>, <c>StatusNoBaselineRelease</c>, the "part 002 is missing"
    /// text, and the <c>Error: …</c> that <c>ResolvePayloadUrlsAsync</c> sets before
    /// <see cref="InstallAsync"/> bails) reached nobody. That is what made pressing Install against
    /// a mod whose release 404s look like the button was dead. Same rule as the update CTA: only
    /// what is MIRRORED into the dashboard is real UI.</para>
    /// </summary>
    private string _statusMessage = "";

    private void SetStatus(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SetStatus(message));
            return;
        }

        _statusMessage = message ?? "";
        MainTabsControl.StatusText.Text = _statusMessage;
        PaintIdleStatusLine();
    }

    /// <summary>
    /// Puts <see cref="_statusMessage"/> on screen — and ONLY that.
    ///
    /// <para><b>It used to call <see cref="SyncDashboardProgressFromLegacyPanel"/>, which was
    /// badly out of proportion.</b> That mirrors the WHOLE strip — speed, ETA, percent, the
    /// pause/cancel row and the ProgressBar's <c>Value</c>/<c>IsIndeterminate</c> — so every one of
    /// 84 status messages rewrote all of it, including while idle, where setting an indeterminate
    /// bar starts an animation that then runs for ever. During an operation it was pure
    /// duplication: <c>_dashboardProgressPump</c> already mirrors the strip every 200 ms.</para>
    ///
    /// <para>Only the idle branch is written, because that is the only state in which the status
    /// line is what the subtitle shows; while an operation runs the pump owns it and displays the
    /// progress step instead.</para>
    /// </summary>
    private void PaintIdleStatusLine()
    {
        if (DashboardProgressSubtitle == null) return;
        if (_progressState != ProgressState.Idle) return;
        DashboardProgressSubtitle.Text = _statusMessage;
    }

    /// <summary>
    /// Drops the status line. Called where a message would otherwise outlive what it is ABOUT: a
    /// stale error must not sit under a running operation, and one mod's status must never be read
    /// as belonging to the mod now on screen. Without these the fix above trades silence for a lie.
    /// </summary>
    private void ClearStatus()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(ClearStatus);
            return;
        }

        _statusMessage = "";
        MainTabsControl.StatusText.Text = "";
        PaintIdleStatusLine();
    }

    private void SetBusy(bool busy, bool checkOnly = false)
    {
        _isBusy = busy;
        _isCheckOnly = busy && checkOnly;
        // Remember which mod a REAL op belongs to, so switching to a different mod can leave
        // its buttons live (background op). Cleared when the op ends.
        if (busy && !checkOnly)
        {
            _operatingModId = _updateService.Profile.Id;
            _lastOperationModId = _operatingModId;
            ScheduleLibraryRefresh();
            // Default target = the active install (update / repair / verify). InstallAsync
            // overrides it with the NEW folder right after SetBusy(true) for a copy install.
            _operatingInstallPath = _updateService.InstallPath;
            // A real operation starts: whatever was last reported describes what came BEFORE it,
            // so leaving it up would put a stale error under a running install.
            ClearStatus();
        }
        else if (!busy)
        {
            _operatingModId = null;
            _operatingInstallPath = null;
            _operationIsBackgroundable = false;   // each op re-arms this after SetBusy(true)
        }

        // Lock the Mod Properties language tab during REAL ops (install / update /
        // repair) so the user can't swap translation data files mid-write. The
        // read-only check (checkOnly) doesn't mutate the install, so it doesn't lock.
        _modPropertiesDialog?.SetModBusy(busy && !checkOnly);
        // Update button is always disabled while busy — we genuinely don't
        // know what's available to download until the manifest fetch
        // completes, so letting the user click "Update" early would be
        // racy.
        ActionPanelControl.UpdateButton.IsEnabled = !busy;

        if (busy && checkOnly)
        {
            // Read-only check (CheckAsync's MD5 + manifest fetch): doesn't
            // modify the install, doesn't download anything. There's no
            // reason to lock Play or Settings during it — blocking them
            // just makes every mod switch feel sluggish (Play stays grey
            // for a second or two while the launcher is silently sniffing
            // the disk). Keep them live; the operation is reentrancy-safe
            // because CheckAsync's "if (_isBusy) return" guard at the top
            // still prevents a second check from piling on top of the
            // first.
            ActionPanelControl.MoreButton.IsEnabled = true;
            ActionPanelControl.PlayButton.IsEnabled = PrimaryActionEnabled();
        }
        else
        {
            // Verify / Repair / Uninstall live in the gear menu now and are
            // gated by their own MenuItem.IsEnabled inside MoreButton_Click.
            // The gear button itself stays live — its menu items handle their
            // own disabled states — but we lock it during ops so the user can't
            // fire a second flow on top of the running one.
            ActionPanelControl.MoreButton.IsEnabled = !busy;
            ActionPanelControl.PlayButton.IsEnabled = !busy && PrimaryActionEnabled();
        }

        // Gate the VISIBLE cinema-hero buttons by whether the DISPLAYED mod is the one this
        // op runs on — so an install on mod A leaves mod B's PLAY live when the user switches
        // to it (background op). See RefreshOperationGate.
        RefreshOperationGate();
    }

    /// <summary>
    /// True when the CURRENTLY DISPLAYED mod is the one a real op is running on — i.e. its
    /// action buttons + progress strip should reflect the busy op. False when idle, during a
    /// read-only check, or when the user switched to a DIFFERENT mod while an op runs in the
    /// background.
    /// </summary>
    private bool DisplayedModIsOperating
    {
        get
        {
            if (!_isBusy || _isCheckOnly || _operatingModId == null) return false;
            if (!string.Equals(_operatingModId, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
                return false;
            // Same mod. Gate this view only if it IS the copy being operated on. A DIFFERENT
            // already-installed copy of the same mod (its own path) stays playable while a new
            // copy installs. A fresh install (displayed path empty → nothing else to play) or an
            // unknown op target gates as before.
            var displayedPath = _updateService.InstallPath;
            if (string.IsNullOrEmpty(displayedPath) || string.IsNullOrEmpty(_operatingInstallPath))
                return true;
            return ModState.PathEquals(_operatingInstallPath, displayedPath);
        }
    }

    /// <summary>
    /// Sets the three visible hero buttons' enabled state from "is the displayed mod mid-op".
    /// The primary CTA + gear are blocked only for the mod that is actually operating; the
    /// MODS switch is ALWAYS live (switching to another installed mod is the whole point of
    /// background ops). Called from SetBusy, after a mod switch, and from SetPrimaryAction.
    /// </summary>
    private void RefreshOperationGate()
    {
        bool displayedBusy = DisplayedModIsOperating;
        DashboardPlayButton.IsEnabled =
            !displayedBusy && _primaryAction != PrimaryAction.Hidden && PrimaryActionEnabled();
        // Settings (gear) + MODS switch are ALWAYS enabled — Properties (settings, manage
        // installs, view logs) must stay reachable during an op; its destructive actions
        // (Verify/Repair/Uninstall) self-gate on _isBusy and the language tab locks via SetModBusy.
        DashboardSettingsButton.IsEnabled = true;
        DashboardChangeModButton.IsEnabled = true;
    }

    /// <summary>
    /// Whether the primary button is actionable for its CURRENT mode. The
    /// PlayButton element does multiple jobs (Install / Update / Play /
    /// Stop), so a blanket "_modIsInstalled" gate would wrongly grey out the
    /// Install button on a fresh install. Gate each mode by what actually
    /// needs to be true:
    ///   * Install — always actionable (the whole point is to install)
    ///   * Update  — actionable; pending-downloads count gates visibility,
    ///               not enabled state
    ///   * Play    — needs an installed mod and the game not already running
    ///   * Stop    — only meaningful while the game is running
    ///   * Hidden  — N/A
    /// </summary>
    private bool PrimaryActionEnabled() => _primaryAction switch
    {
        PrimaryAction.Install => true,
        PrimaryAction.Update  => true,
        PrimaryAction.Play    => _modIsInstalled && !_isGameRunning,
        PrimaryAction.Stop    => _isGameRunning,
        _                     => false,
    };

    private void ResetProgressUI()
    {
        ProgressPanelControl.PatchProgress.Value = 0;
        ProgressPanelControl.OverallProgress.Value = 0;
        ProgressPanelControl.PatchBytesText.Text = "";
        ProgressPanelControl.OverallBytesText.Text = "";
        ProgressPanelControl.SpeedText.Text = "";
        ProgressPanelControl.EtaText.Text = "";
        ProgressPanelControl.LblCurrentPatch.Text = Strings.Get("ProgressCurrentPatch");
    }

    /// <summary>
    /// Resets the progress strip to idle — but NOT while a background op is live, so a
    /// mod/copy switch during an install (which routes through ApplyCheckResult for the
    /// switched-to copy) doesn't wipe the running op's bar / speed / eta. The op keeps
    /// painting ProgressPanelControl and the pump mirrors it; after the op ends
    /// (_operatingModId == null) this resets normally.
    /// </summary>
    private void MaybeResetProgressUI()
    {
        if (_operatingModId == null) ResetProgressUI();
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return $"{size:0.##} {units[unit]}";
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts.TotalSeconds < 60) return $"{(int)ts.TotalSeconds}s";
        if (ts.TotalMinutes < 60) return $"{(int)ts.TotalMinutes}m {ts.Seconds:00}s";
        return $"{(int)ts.TotalHours}h {ts.Minutes:00}m";
    }

    /// <summary>
    /// Picks the right localized label for the speed text based on what the
    /// current bytes-per-second figure actually represents:
    ///   - Download:    network throughput from GitHub
    ///   - Extract:     decompression speed from the temp ZIP
    ///   - Clone / Mod: SSD copy speed
    ///   - everything else: generic "Speed:" fallback
    /// </summary>
    private static string SpeedLabelKeyForPhase(InstallPhase phase) => phase switch
    {
        InstallPhase.Download   => "ProgressSpeedDownload",
        InstallPhase.Extract    => "ProgressSpeedExtract",
        InstallPhase.Clone      => "ProgressSpeedCopy",
        InstallPhase.ModOverlay => "ProgressSpeedCopy",
        _                       => "ProgressSpeed",
    };

    // ------------------------------------------------------------------------
    // Update flow helpers (speed label, status text)
    // ------------------------------------------------------------------------

    /// <summary>
    /// Same idea as <see cref="SpeedLabelKeyForPhase"/> but for the update
    /// flow's sub-phases: bytes/sec means network throughput while
    /// downloading and disk read while applying. "Verify" doesn't get its
    /// own label because it's instantaneous and visible only as a brief
    /// flash on the dot.
    /// </summary>
    private static string UpdateSpeedLabelKeyForPhase(UpdatePhase phase) => phase switch
    {
        UpdatePhase.Download => "ProgressSpeedDownload",
        UpdatePhase.Apply    => "ProgressSpeedCopy",
        UpdatePhase.Verify   => "ProgressSpeedVerify",
        _                    => "ProgressSpeed",
    };

    // ------------------------------------------------------------------------
    // More menu / Uninstall
    // ------------------------------------------------------------------------

    private void MoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (ActionPanelControl.MoreButton.ContextMenu == null) return;

        // Folders submenu — Open variants are enabled only when the path is
        // resolvable on disk; Select variants are always available unless
        // we're busy (the user might be trying to fix a detection problem).
        // Use the GLOBAL AoE3 detection (not the active mod's executable
        // lookup) so "Open AoE3 folder" stays enabled even when the active
        // mod is one whose executable doesn't exist (e.g. a community mod
        // the user hasn't installed yet).
        bool aoe3Detected = GameLauncher.FindAoe3Install(_config) != null;

        ActionPanelControl.MenuOpenAoE3Folder.IsEnabled = aoe3Detected;
        ActionPanelControl.MenuSelectModFolder.IsEnabled = !_isBusy;
        ActionPanelControl.MenuSelectAoE3Folder.IsEnabled = !_isBusy;

        // User data submenu — gated by whether the active mod declares a
        // user-data folder. Mods that don't (e.g. overlay mods sharing the
        // AoE3 vanilla folder) hide the whole submenu so the items don't
        // suggest a feature that wouldn't do anything.
        var userDataFolderName = UserDataService.ResolveFolderName(_updateService.Profile, _config);
        var userDataActive = !string.IsNullOrEmpty(userDataFolderName);
        ActionPanelControl.MenuUserData.Visibility = userDataActive
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (userDataActive)
        {
            var hasUserData = UserDataService.HasExistingUserData(userDataFolderName);
            var backups = UserDataService.ListBackups(userDataFolderName);

            ActionPanelControl.MenuOpenUserDataFolder.IsEnabled =
                UserDataService.GetUserDataFolder(userDataFolderName) != null;
            ActionPanelControl.MenuCreateBackupNow.IsEnabled = !_isBusy && hasUserData;
            ActionPanelControl.MenuRestoreUserData.IsEnabled = !_isBusy && backups.Count > 0;

            // Append the count of available backups to the Restore label so
            // the user knows at a glance whether they have anything to
            // restore.
            var restoreLabel = Strings.Get("MenuRestoreUserData");
            if (backups.Count > 0)
                restoreLabel = $"{restoreLabel}  ({backups.Count})";
            ActionPanelControl.MenuRestoreUserData.Header = restoreLabel;
        }

        // Health-check + maintenance actions
        ActionPanelControl.MenuCheckForUpdates.IsEnabled = !_isBusy && _modIsInstalled;
        // Repair re-runs the install pipeline, so it only makes sense for
        // mechanisms the launcher knows how to install from. DelegatedExternal
        // / Manual mods (updated by the mod's own tool) get their entry
        // disabled — clicking it would otherwise fail with "no payload URL".
        bool launcherCanInstall =
            _updateService.Profile.UpdateMechanism == ModUpdateMechanism.WolPatcher
            || _updateService.Profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases;
        ActionPanelControl.MenuRepairInstall.IsEnabled = !_isBusy && _modIsInstalled && launcherCanInstall;
        // "Install another copy" — available once the mod is installed, for any
        // installable (non-stock) mod. Installs an isolated clone in a new folder.
        ActionPanelControl.MenuInstallAnotherCopy.IsEnabled =
            !_isBusy && _modIsInstalled && launcherCanInstall
            && !_updateService.Profile.IsStockGame;

        // Verify is now profile-aware: it only enforces the WoL-specific
        // markers when the active mod actually uses the WolPatcher pipeline;
        // for every other mod it falls back to "probe file present + no
        // zero-byte content files". Safe to leave clickable for any
        // installed mod.
        ActionPanelControl.MenuVerifyFiles.IsEnabled = !_isBusy && _modIsInstalled;
        // ViewLogs is always available — useful even when no mod is installed.
        ActionPanelControl.MenuViewLogs.IsEnabled = true;

        // Game-language submenu — populated each time the menu opens so
        // the available list reflects the latest registry state and the
        // active translation indicator is up to date.
        ActionPanelControl.MenuGameLanguage.IsEnabled = !_isBusy && _modIsInstalled;
        PopulateGameLanguageMenu();

        ActionPanelControl.UninstallMenuItem.IsEnabled = !_isBusy && _modIsInstalled;
        // Open to the right of the Settings button, with a small gap so the
        // menu doesn't visually touch the button. WPF auto-flips to the
        // left side if there's not enough room (e.g. very narrow window).
        ActionPanelControl.MoreButton.ContextMenu.PlacementTarget = ActionPanelControl.MoreButton;
        ActionPanelControl.MoreButton.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
        ActionPanelControl.MoreButton.ContextMenu.HorizontalOffset = 8;
        ActionPanelControl.MoreButton.ContextMenu.VerticalOffset = 0;
        ActionPanelControl.MoreButton.ContextMenu.IsOpen = true;
    }

    private void MenuSelectModFolder_Click(object sender, RoutedEventArgs e)
    {
        // Reuse the existing browse-mod logic
        BrowseButton_Click(sender, e);
    }

    private void MenuSelectAoE3Folder_Click(object sender, RoutedEventArgs e)
    {
        // Reuse the existing browse-AoE3 logic
        BrowseAoE3Button_Click(sender, e);
    }

    /// <summary>
    /// Opens the detected Age of Empires III install folder in Explorer.
    /// Walks up from the detected age3y.exe so the user lands on the AoE3
    /// root instead of `bin\` (Steam layout).
    ///
    /// Uses the global AoE3 detector (not the active mod's executable
    /// lookup), so this opens the user's AoE3 folder even when the active
    /// mod ships a different .exe name or isn't installed yet.
    /// </summary>
    private void MenuOpenAoE3Folder_Click(object sender, RoutedEventArgs e)
    {
        var exePath = GameLauncher.FindAoe3Install(_config);
        if (string.IsNullOrEmpty(exePath))
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgOpenFolderNotFoundTitle"),
                Strings.Get("DlgOpenAoE3NotFoundBody"),
                ConfirmTone.Info);
            return;
        }

        // Walk up from age3y.exe to find the AoE3 install root (the folder
        // that contains data\, sound\, art\, etc., one level above bin\ on
        // Steam layouts).
        var folder = Path.GetDirectoryName(exePath);
        if (!string.IsNullOrEmpty(folder)
            && string.Equals(Path.GetFileName(folder), "bin", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(folder);
            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                folder = parent;
        }

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgOpenFolderNotFoundTitle"),
                Strings.Get("DlgOpenAoE3NotFoundBody"),
                ConfirmTone.Info);
            return;
        }
        OpenFolderInExplorer(folder);
    }

    // ------------------------------------------------------------------------
    // Game-language submenu (community translations)
    // ------------------------------------------------------------------------

    /// <summary>
    /// Builds the contents of the "Idioma del juego" submenu. Always shows:
    ///   - "English (default)" with a check if no translation is active
    ///   - One entry per available pack from the index (or installed locally
    ///     if the index couldn't be fetched)
    ///   - "Refresh list" at the bottom
    /// </summary>
    private void PopulateGameLanguageMenu()
    {
        ActionPanelControl.MenuGameLanguage.Items.Clear();

        var installPath = _updateService.InstallPath;
        var translationsService = !string.IsNullOrEmpty(installPath)
            ? TranslationService.ForProfile(installPath, _updateService.Profile)
            : null;

        var activeId = _config.GetActiveState().ActiveTranslationId ?? "";
        var installed = translationsService?.ListInstalled() ?? new List<TranslationManifest>();

        // English entry — always first, always available
        var english = new System.Windows.Controls.MenuItem
        {
            Header = string.IsNullOrEmpty(activeId)
                ? $"🇬🇧  {Strings.Get("MenuLangEnglish")}  ✓"
                : $"🇬🇧  {Strings.Get("MenuLangEnglish")}",
            Foreground = Brush(string.IsNullOrEmpty(activeId) ? "#9bd99b" : "White"),
        };
        english.Click += (_, _) => RevertToEnglish();
        ActionPanelControl.MenuGameLanguage.Items.Add(english);

        ActionPanelControl.MenuGameLanguage.Items.Add(new System.Windows.Controls.Separator
        {
            Background = Brush("#3a3d44"),
        });

        // Build the union of registry entries + locally installed packs.
        // Registry entry takes priority (has the downloadUrl for updates).
        var entries = new Dictionary<string, TranslationIndexEntry>(StringComparer.OrdinalIgnoreCase);
        if (_cachedTranslationIndex != null)
        {
            foreach (var e in _cachedTranslationIndex.Translations)
                entries[e.Id] = e;
        }
        foreach (var m in installed)
        {
            if (entries.ContainsKey(m.Id)) continue;
            // Local-only pack (sideloaded). Synthesize a minimal index entry
            // so we can show it in the menu even without a server listing.
            entries[m.Id] = new TranslationIndexEntry
            {
                Id = m.Id,
                Name = m.Name,
                Author = m.Author,
                Version = m.Version,
                CompatibleWith = m.CompatibleWith,
            };
        }

        if (entries.Count == 0)
        {
            // Nothing in the index and nothing locally installed — show a
            // disabled placeholder so the user knows the system is working
            // but there's just no content yet.
            ActionPanelControl.MenuGameLanguage.Items.Add(new System.Windows.Controls.MenuItem
            {
                Header = Strings.Get("MenuLangNoneAvailable"),
                IsEnabled = false,
                Foreground = Brush("#888"),
            });
        }
        else
        {
            var currentMod = _updateService.CurrentVersion?.Ver;
            // Active first → compatible-with-installed-version → newest → name
            // (shared with the Mod Properties tab via OrderForDisplay).
            var ordered = Models.TranslationCompat.OrderForDisplay(
                entries.Values, _cachedTranslationIndex?.Translations, currentMod, activeId);
            foreach (var entry in ordered)
            {
                var item = BuildLanguageMenuItem(entry, installed, activeId, currentMod);
                ActionPanelControl.MenuGameLanguage.Items.Add(item);
            }
        }

        ActionPanelControl.MenuGameLanguage.Items.Add(new System.Windows.Controls.Separator
        {
            Background = Brush("#3a3d44"),
        });

        // Refresh list — fetches the index from GitHub again. StaysOpenOnClick
        // keeps the gear menu (and this submenu) open while the async fetch
        // runs, so the user can see the updated list and keep clicking other
        // options without having to reopen the menu.
        var refresh = new System.Windows.Controls.MenuItem
        {
            Header = $"🔄  {Strings.Get("MenuLangRefresh")}",
            StaysOpenOnClick = true,
        };
        refresh.Click += async (_, _) =>
        {
            // Briefly switch the label so the user sees "doing it now" — the
            // fetch is async and may take a second or two over the network.
            var originalHeader = refresh.Header;
            refresh.Header = $"⏳  {Strings.Get("MenuLangRefreshing")}";
            refresh.IsEnabled = false;

            await RefreshTranslationIndexAsync(reportStatus: true);

            // Rebuild the submenu so the new entries from the just-fetched
            // index appear immediately. The submenu Popup stays open across
            // this rebuild because StaysOpenOnClick suppresses auto-close.
            PopulateGameLanguageMenu();

            // PopulateGameLanguageMenu re-adds a fresh refresh item, so the
            // restoration of `originalHeader` here is only relevant if the
            // user clicked while the menu was about to close. Cheap to do.
            refresh.Header = originalHeader;
            refresh.IsEnabled = true;
        };
        ActionPanelControl.MenuGameLanguage.Items.Add(refresh);

        // (The translator-facing "Package my translation" tool moved out of
        // this gear submenu — it now lives in Launcher Settings → Translations,
        // globalised across mods. The packager dialog used to be hard-coded
        // to the launcher's active mod, which forced translators to switch
        // mods before packaging for a different one.)
    }

    private System.Windows.Controls.MenuItem BuildLanguageMenuItem(
        TranslationIndexEntry entry,
        List<TranslationManifest> installed,
        string activeId,
        string? currentModVersion)
    {
        bool isActive = string.Equals(activeId, entry.Id, StringComparison.OrdinalIgnoreCase);
        var local = installed.FirstOrDefault(m => string.Equals(m.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
        bool isInstalled = local != null;
        bool hasUpdate = isInstalled
            && !string.IsNullOrEmpty(entry.Version)
            && !string.IsNullOrEmpty(local!.Version)
            && entry.Version != local.Version;

        // Build the header. Shows BOTH the pack version (so the user knows
        // which release of the translation they're looking at) AND the
        // compatible mod versions (so they know if it'll work with their
        // install). Format:
        //   <flag>  <name>  v<pack>  (mod <X>, <Y>)  · <author>  <indicators>
        string header = $"{LanguageFlag(entry.Id)}  {entry.Name}";
        if (!string.IsNullOrEmpty(entry.Version)) header += $"  v{entry.Version}";
        if (entry.CompatibleWith.Count > 0)
        {
            var label = Strings.Format(
                "MenuLangModVersionLabel",
                string.Join(", ", entry.CompatibleWith));
            header += $"  {label}";
        }
        if (!string.IsNullOrEmpty(entry.Author)) header += $"  · {entry.Author}";

        if (isActive) header += "  ✓";
        else if (hasUpdate) header += $"  🆕 → v{entry.Version}";

        // Compatibility: a pack the translator didn't declare for this mod version
        // is shown with a warning (amber + ⚠) but NOT disabled — matching the
        // LANGUAGE-tab cards — so the user can apply it under their own
        // responsibility (the apply dialog confirms first). Empty declared list is
        // "unknown", not a warning. The active pack stays green.
        bool incompatible = Models.TranslationCompat.IsVersionBlocked(
            entry.CompatibleWith, currentModVersion);
        if (incompatible) header += "  ⚠";
        // Positive counterpart: the translator declared this installed version → ✓ green.
        bool compatible = !isActive && !incompatible
            && Models.TranslationCompat.IsCompatible(entry.CompatibleWith, currentModVersion);
        if (compatible) header += "  ✓";

        var item = new System.Windows.Controls.MenuItem
        {
            Header = header,
            // Active / compatible = green; incompatible = amber warning; otherwise
            // white (unknown). Always enabled — incompatibility is a warning the
            // user can override, not a block.
            Foreground = Brush(isActive || compatible ? "#9bd99b" : (incompatible ? "#E0B341" : "White")),
        };
        item.Click += (_, _) => ApplyTranslationAsync(entry);
        return item;
    }

    private static string LanguageFlag(string id) => id.ToLowerInvariant() switch
    {
        "es" or "es-es" or "es-mx" or "es-ar" => "🇪🇸",
        "fr" or "fr-fr" => "🇫🇷",
        "de" or "de-de" => "🇩🇪",
        "it" or "it-it" => "🇮🇹",
        "pt" or "pt-pt" => "🇵🇹",
        "pt-br" => "🇧🇷",
        "ru" or "ru-ru" => "🇷🇺",
        "zh" or "zh-cn" or "zh-tw" => "🇨🇳",
        "ja" or "ja-jp" => "🇯🇵",
        "ko" or "ko-kr" => "🇰🇷",
        "pl" or "pl-pl" => "🇵🇱",
        _ => "🌐",
    };

    /// <summary>
    /// Fetches the translation index from GitHub. Each release of the
    /// configured <c>config.TranslationsRepo</c> is one self-contained
    /// translation pack (its <c>translation.json</c> manifest plus the
    /// localized files in a <c>.zip</c>), so we just list releases via
    /// the GitHub API and read the manifests directly.
    /// </summary>
    /// <param name="reportStatus">
    /// True when the user explicitly asked for a refresh — surfaces a status
    /// message in the main window. False when called as part of the silent
    /// startup pre-fetch (we don't want it stomping over CheckAsync's output).
    /// </param>
    private async Task RefreshTranslationIndexAsync(bool reportStatus = false)
    {
        try
        {
            var svc = _updateService;
            var (index, results) = await FetchTranslationIndexAsync(svc);
            // The player may have switched mods while the sources were being read.
            if (!ReferenceEquals(svc, _updateService)) return;

            _cachedTranslationIndex = index;
            _translationFetches[svc.Profile.Id] = (index, results, DateTime.UtcNow);

            // Notification bell: surface versions that appeared since the user's baseline
            // for this mod. "Complete" only when every source answered — a baseline seeded
            // from a partial look would ring for the missing sources' old versions later.
            if (index != null)
                NotifyNewTranslations(svc.Profile, index, results.All(r => r.Reachable));

            if (reportStatus)
            {
                if (_cachedTranslationIndex == null)
                    SetStatus(Strings.Get("StatusLangIndexUnavailable"));
                else
                    SetStatus(Strings.Format("StatusLangIndexLoaded",
                        _cachedTranslationIndex.Translations.Count));
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Translation index refresh error: {ex.Message}");
            if (reportStatus)
                SetStatus(Strings.Get("StatusLangIndexUnavailable"));
        }
    }

    /// <summary>Re-reads the active mod's translations and repaints an open Language tab.</summary>
    private async Task RefreshTranslationsAndLanguageTabAsync()
    {
        await RefreshTranslationIndexAsync(reportStatus: false);
        if (_modPropertiesDialog != null
            && string.Equals(_modPropertiesDialog.ProfileId, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
            _modPropertiesDialog.SetTranslationIndex(_cachedTranslationIndex);
    }

    /// <summary>Last translation look per mod: the cards, what each source answered, and when.</summary>
    private readonly Dictionary<string, (TranslationIndex? Index, List<SourceFetchResult> Results, DateTime FetchedUtc)>
        _translationFetches = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How old a translation look may be before opening the Language tab refreshes it.</summary>
    private static readonly TimeSpan TranslationIndexMaxAge = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Reads every source <paramref name="svc"/>'s mod takes translations from and builds its
    /// cards. The ONE place that does it — the startup refresh, the Language tab, the add-source
    /// check and the background sweep all come through here, so they can never disagree about
    /// which sources a mod reads or how they are grouped.
    /// </summary>
    private static async Task<(TranslationIndex? Index, List<SourceFetchResult> Results)> FetchTranslationIndexAsync(
        UpdateService svc)
    {
        var sources = svc.EffectiveTranslationSources();
        if (sources.IsEmpty) return (null, new List<SourceFetchResult>());
        var results = await new TranslationRegistryService().FetchSourcesAsync(sources);
        if (results.Count > 0 && results.All(r => !r.Reachable)) return (null, results);
        return (new TranslationIndex
        {
            Translations = TranslationSourceGrouping.BuildForMod(results, svc.Profile.Id),
        }, results);
    }

    /// <summary>
    /// The cards the Language tab shows for <paramref name="svc"/>'s mod. Reused when fresh
    /// (younger than <see cref="TranslationIndexMaxAge"/>) unless <paramref name="force"/>, so
    /// opening the tab shows a translator's new version without anyone pressing Refresh — the
    /// launcher may have been sitting in the tray for days.
    /// </summary>
    private async Task<TranslationIndex?> TranslationIndexForDialogAsync(UpdateService svc, bool force)
    {
        if (!force && _translationFetches.TryGetValue(svc.Profile.Id, out var last)
            && DateTime.UtcNow - last.FetchedUtc < TranslationIndexMaxAge)
            return last.Index;

        if (ReferenceEquals(svc, _updateService)
            || string.Equals(svc.Profile.Id, _updateService.Profile.Id, StringComparison.OrdinalIgnoreCase))
        {
            await RefreshTranslationIndexAsync(reportStatus: force);
            return _cachedTranslationIndex;
        }

        var (index, results) = await FetchTranslationIndexAsync(svc);
        _translationFetches[svc.Profile.Id] = (index, results, DateTime.UtcNow);
        return index;
    }

    /// <summary>The rows of the Language tab's sources list for <paramref name="svc"/>'s mod.</summary>
    private List<TranslationSourceRow> BuildTranslationSourceRows(UpdateService svc)
    {
        _translationFetches.TryGetValue(svc.Profile.Id, out var last);
        var rows = new List<TranslationSourceRow>();
        foreach (var (source, official) in svc.EffectiveTranslationSources().All)
        {
            var r = last.Results?.FirstOrDefault(x =>
                string.Equals(x.Source.Key, source.Key, StringComparison.OrdinalIgnoreCase));
            var packs = r == null
                ? -1
                : last.Index?.Translations.Count(e =>
                    string.Equals(e.SourceKey, source.Key, StringComparison.OrdinalIgnoreCase)) ?? 0;
            rows.Add(new TranslationSourceRow(
                source.Key,
                r != null && r.Reachable ? r.Label : source.DisplayLocation,
                source.Location, source.Kind, official,
                r?.Reachable ?? true, r?.ErrorKey, packs));
        }
        return rows;
    }

    /// <summary>
    /// Adds a translator's source from what the player typed or pasted (the Language tab, or a
    /// confirmed <c>wol-launcher://add-source</c> link). The source is READ FIRST: a link that
    /// isn't public, isn't an index, or doesn't exist is reported and NOT saved, so the list
    /// never fills with sources that silently produce nothing. A source that works but has no
    /// pack for this mod yet IS saved — sources are launcher-wide, and its next version may be.
    /// </summary>
    /// <returns>Whether it was added, and the line to show the player.</returns>
    private async Task<(bool Added, string Message)> AddTranslationSourceAsync(string input, UpdateService svc)
    {
        if (!TranslationSourceRef.TryParse(input, out var source, out var reason) || source == null)
            return (false, Strings.Get(reason));
        if (_config.CommunityTranslationsDisabled)
            return (false, Strings.Get("TxSrcAddDisabled"));

        // Already followed — as an added source, or as this mod's own repository. Checked against
        // the config itself, because sources are launcher-wide (a link can arrive while a mod
        // that takes no translations is on screen).
        bool SameSource(string raw) => TranslationSourceRef.TryParse(raw, out var s, out _) && s != null
                                       && string.Equals(s.Key, source.Key, StringComparison.OrdinalIgnoreCase);
        bool isRepo = source.Kind == TranslationSourceKind.GitHubFolder;
        var ownRepo = svc.Profile.Translations?.FolderRepo;
        if (_config.GetExtraTranslationsFolderRepos().Any(SameSource)
            || _config.GetExtraTranslationIndexUrls().Any(SameSource)
            || (isRepo && !string.IsNullOrWhiteSpace(ownRepo) && SameSource(ownRepo!)))
            return (false, Strings.Get("TxSrcAddAlready"));

        var current = isRepo ? _config.GetExtraTranslationsFolderRepos() : _config.GetExtraTranslationIndexUrls();
        if (current.Length >= LauncherConfig.MaxExtraTranslationSources)
            return (false, Strings.Get("TxSrcAddTooMany"));

        SourceFetchResult result;
        try
        {
            result = await new TranslationRegistryService().FetchSourceAsync(source, isOfficial: false);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Add translation source '{source}' failed: {ex.Message}");
            result = SourceFetchResult.Failed(source, false, "TxSrcErrUnreachable", ex.Message);
        }
        if (!result.Reachable)
            return (false, Strings.Format("TxSrcAddFailed", Strings.Get(result.ErrorKey ?? "TxSrcErrUnreachable")));

        if (isRepo)
            _config.ExtraTranslationsFolderRepos = current.Append(source.Location).ToArray();
        else
            _config.ExtraTranslationIndexUrls = current.Append(source.Location).ToArray();
        _config.Save();
        _launcherSettingsDialog?.ReloadTranslationSources();
        DiagnosticLog.Write($"Translation source added: {source} ('{result.Label}').");

        if (svc.Profile.Translations == null)
            return (true, Strings.Format("TxSrcAddedGeneric", result.Label));

        var forThisMod = TranslationSourceGrouping.ForMod(result.Versions, svc.Profile.Id).Count;
        await TranslationIndexForDialogAsync(svc, force: true);
        return (true, forThisMod > 0
            ? Strings.Format("TxSrcAddedWithPacks", result.Label, forThisMod)
            : Strings.Format("TxSrcAddedNoPacks", result.Label, svc.Profile.DisplayName));
    }

    private bool _addSourcePromptOpen;

    /// <summary>
    /// A <c>wol-launcher://add-source</c> link. Any web page can fire one, so nothing happens
    /// without the player's say-so: the confirmation shows the full address and its host (in
    /// punycode, so a look-alike host can't pass for a real one), warns that the source is not
    /// the mod's own, and has CANCEL as the default button. A second link while the question is
    /// open is ignored rather than stacked.
    /// </summary>
    private async Task HandleAddSourceDeepLinkAsync(TranslationSourceRef source)
    {
        if (_addSourcePromptOpen) return;
        _addSourcePromptOpen = true;
        try
        {
            if (_config.CommunityTranslationsDisabled)
            {
                ThemedConfirmDialog.Notice(this,
                    Strings.Get("DlgAddSourceTitle"),
                    Strings.Get("TxSrcAddDisabled"),
                    ConfirmTone.Info);
                return;
            }

            var address = source.Kind == TranslationSourceKind.GitHubFolder
                ? $"https://github.com/{source.Location}"
                : (Uri.TryCreate(source.Location, UriKind.Absolute, out var u) ? u.AbsoluteUri : source.Location);
            var host = Uri.TryCreate(address, UriKind.Absolute, out var hu) ? hu.IdnHost : "";

            bool confirmed = ThemedConfirmDialog.Ask(this,
                Strings.Get("DlgAddSourceTitle"),
                Strings.Format("DlgAddSourceBody", address, host),
                Strings.Get("DlgAddSourceConfirm"),
                Strings.Get("BtnCancel"),
                ConfirmTone.Warning,
                defaultIsCancel: true);
            if (!confirmed)
            {
                DiagnosticLog.Write("DeepLink: add-source declined by the player.");
                return;
            }

            var (added, message) = await AddTranslationSourceAsync(source.Location, _updateService);
            SetStatus(message);
            if (added && _updateService.Profile.Translations != null)
            {
                // Straight to where the new source's cards are.
                OpenModPropertiesDialog(_updateService.Profile);
                _modPropertiesDialog?.ShowLanguageTab();
            }
            else
            {
                ThemedConfirmDialog.Notice(this,
                    Strings.Get("DlgAddSourceTitle"),
                    message,
                    added ? ConfirmTone.Done : ConfirmTone.Caution);
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"DeepLink add-source failed: {ex.Message}");
        }
        finally
        {
            _addSourcePromptOpen = false;
        }
    }

    /// <summary>Forgets an added source (no file is touched) and refreshes the cards.</summary>
    private async Task RemoveTranslationSourceAsync(string key, UpdateService svc)
    {
        bool Matches(string raw) =>
            TranslationSourceRef.TryParse(raw, out var s, out _) && s != null
            && string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase);

        var repos = _config.GetExtraTranslationsFolderRepos();
        var urls = _config.GetExtraTranslationIndexUrls();
        var keptRepos = repos.Where(r => !Matches(r)).ToArray();
        var keptUrls = urls.Where(u => !Matches(u)).ToArray();
        if (keptRepos.Length == repos.Length && keptUrls.Length == urls.Length) return;

        _config.ExtraTranslationsFolderRepos = keptRepos;
        _config.ExtraTranslationIndexUrls = keptUrls;
        _config.Save();
        _launcherSettingsDialog?.ReloadTranslationSources();
        DiagnosticLog.Write($"Translation source removed: {key}.");
        await TranslationIndexForDialogAsync(svc, force: true);
    }

    /// <summary>
    /// Diffs a mod's freshly-read translations against the per-mod baseline and rings each
    /// genuinely new VERSION (<see cref="TranslationNotificationPlanner"/>) — a translator the
    /// player follows publishing a new version rings even when it isn't the newest overall. The
    /// first complete look at a mod records everything silently.
    /// </summary>
    /// <param name="lookIsComplete">False for the background sweep, which reads only added sources.</param>
    private void NotifyNewTranslations(ModProfile profile, TranslationIndex index, bool lookIsComplete)
    {
        var entries = index?.Translations;
        if (entries == null) return;

        var state = _config.GetState(profile.Id);
        var keys = TranslationNotificationPlanner.KeysOf(entries);
        var plan = TranslationNotificationPlanner.Decide(
            state.NotifiedTranslationKeys, state.TranslationVersionBaselineSeeded, lookIsComplete, keys);

        bool changed = false;
        if (plan.SeedSilently.Count > 0)
        {
            state.NotifiedTranslationKeys.AddRange(plan.SeedSilently);
            NotificationCenter.TrimTranslationKeys(state);
            changed = true;
        }
        if (plan.MarkBaselineSeeded)
        {
            state.TranslationVersionBaselineSeeded = true;
            changed = true;
        }
        if (changed) PersistConfigInBackground();

        foreach (var k in plan.Bell)
        {
            var name = !string.IsNullOrWhiteSpace(k.Entry.Name) ? k.Entry.Name : k.Entry.Language;
            var version = k.Version?.Version ?? k.Entry.Version;
            var by = !string.IsNullOrWhiteSpace(k.Version?.Author) ? k.Version!.Author
                : !string.IsNullOrWhiteSpace(k.Entry.Author) ? k.Entry.Author
                : k.Entry.SourceLabel;
            _notifications.RaiseNewTranslation(
                profile.Id, k.Key, k.Entry.Id,
                NoticeText.Of("NotifNewTranslationTitle"),
                NoticeText.Of("NotifNewTranslationVersionBody", profile.DisplayName, name, version, by));
        }
    }

    /// <summary>
    /// Background sweep over INSTALLED mods other than the active one, checking
    /// each for an available update and a new translation, raising deduped
    /// notification-bell items. The active mod is already covered live by
    /// <see cref="ApplyCheckResult"/> / <see cref="RefreshTranslationIndexAsync"/>,
    /// so it's skipped here. Sequential + best-effort to stay within the GitHub
    /// API budget; gated by the same <c>CheckUpdatesOnStartup</c> opt-out as the
    /// rest of the launcher's outbound checks.
    /// </summary>
    /// <summary>
    /// The month's highlights in the bell (2026-11-10). Asks <c>GET /stats/highlights</c> (public)
    /// at most once per sweep, and not at all outside the month's first week or once the month has
    /// been said. A failure marks nothing, so the next sweep tries again.
    /// </summary>
    private async Task MaybeNotifyMonthlyHighlightsAsync()
    {
        var now = DateTime.Now;
        var justEnded = now.AddMonths(-1).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (now.Day > Services.Multiplayer.HighlightsNotice.DaysToSay
            || string.Equals(_config.NotifiedHighlightsMonth, justEnded, StringComparison.Ordinal))
            return;
        var api = _multiplayerSession?.Api;
        if (api == null) return;
        try
        {
            var highlights = await api.GetHighlightsAsync();
            await Dispatcher.InvokeAsync(() =>
            {
                var decision = Services.Multiplayer.HighlightsNotice.Decide(highlights, DateTime.Now, _config.NotifiedHighlightsMonth);
                if (decision.Notify && decision.Month != null)
                {
                    _notifications.RaiseMonthlyHighlights(decision.Month, decision.Title!, decision.Body!);
                    DiagnosticLog.Write($"Notif: the {decision.Month} highlights are in the bell.");
                }
                else if (decision.MarkSeen && decision.Month != null)
                {
                    _config.NotifiedHighlightsMonth = decision.Month;
                    DiagnosticLog.Write($"Notif: {decision.Month} had no rated match; nothing to say.");
                }
                if (decision.MarkSeen) PersistConfigInBackground();
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Notif: the month's highlights could not be read: {ex.Message}");
        }
    }

    private bool _sweepInFlight;

    /// <param name="whole">False between the half hours: only what the feed brings new. With no answer
    /// from it, or the same one as before, there is nothing to do until the next whole sweep.</param>
    private async Task SweepInstalledModsForNotificationsAsync(bool whole = true)
    {
        if (!_config.CheckUpdatesOnStartup || _sweepInFlight) return;
        _sweepInFlight = true;
        try { await SweepForNotificationsAsync(whole); }
        finally { _sweepInFlight = false; }
    }

    private async Task SweepForNotificationsAsync(bool whole)
    {
        // Try the central notification feed ONCE. When it answers (200 fresh or
        // 304-from-cache) it carries every mod's latest version + translation keys,
        // so a single cheap REST call replaces the per-mod GitHub checks below for
        // ALL installed mods. Only a genuine failure (network / bad JSON / a list with
        // no mods) leaves `feed == null` → we fall back to the direct-GitHub path,
        // so the notifier is never a single point of failure.
        NotificationFeed? feed = null;
        bool unchanged = false;
        var feedUrl = ResolveNotificationFeedUrl();
        if (feedUrl != null)
        {
            try
            {
                var fetch = await new NotificationFeedService()
                    .FetchAsync(feedUrl, _config.NotificationFeedETag);
                if (!string.IsNullOrEmpty(fetch.ETag)
                    && !string.Equals(fetch.ETag, _config.NotificationFeedETag, StringComparison.Ordinal))
                {
                    _config.NotificationFeedETag = fetch.ETag;
                    PersistConfigInBackground();
                }
                feed = fetch.Feed;
                unchanged = fetch.Unchanged;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Notif sweep feed fetch failed: {ex.Message}");
            }
        }

        if (feed != null)
        {
            // First the catalog, so what follows already knows a mod that was just added.
            _catalogSignal.Hear(feed.Catalog, ModRegistry.ResolveCatalogRepo(_config.ModsCatalogRepo), DateTime.UtcNow);
            NoteCatalogHeld();
            if (_catalogSignal.Knows(DateTime.UtcNow)) await MaybeForceCatalogRefreshAsync();
            await MaybeAskAboutLauncherAsync(feed.Launcher);
        }
        if (!whole && (feed == null || unchanged)) return;

        // Before the per-mod loop, and independent of it: an announcement is about the project,
        // not about anything the player has installed. A 304 still hands back the cached feed,
        // so this keeps working on the cheap path.
        if (feed != null) MaybeNotifyAnnouncements(feed);

        // Likewise independent of the per-mod loop below, which only visits mods that are
        // INSTALLED: a patch published for a mod you do not have is still news.
        if (feed != null) MaybeNotifyCatalogPatches(feed);

        // Last month's highlights: a public route, asked only in the month's first week and only
        // until the month has been said (or found empty).
        if (whole) await MaybeNotifyMonthlyHighlightsAsync();

        var activeId = _updateService.Profile.Id;
        foreach (var profile in ModRegistry.All)
        {
            if (profile.IsStockGame) continue;
            if (string.Equals(profile.Id, activeId, StringComparison.OrdinalIgnoreCase)) continue;
            var state = _config.GetState(profile.Id);
            if (string.IsNullOrEmpty(state.InstallPath)) continue;   // not installed

            // --- Fast path: data from the central feed (no GitHub traffic) ---
            if (feed != null)
            {
                try
                {
                    await Dispatcher.InvokeAsync(() => ApplyFeedToMod(profile, state, feed));
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"Notif sweep feed-apply failed for '{profile.Id}': {ex.Message}");
                }
                if (!TestChannel.On(profile, state)) continue;
            }

            // --- Fallback: per-mod GitHub checks (feed unavailable) ---
            // One UI-free service per mod, reused for the version + translations-repo checks.
            var svc = new UpdateService(_config, profile);

            // --- Update check for this mod (off the UI thread) ---
            try
            {
                var result = await svc.CheckAsync();
                bool versionKnown = result.CurrentVersion != null;
                var pinned = state.PinnedVersion;
                bool paused = !string.IsNullOrEmpty(pinned)
                    && string.Equals(pinned, result.CurrentVersion?.Ver, StringComparison.OrdinalIgnoreCase);
                await Dispatcher.InvokeAsync(() => MaybeNotifyUpdateAvailable(
                    profile, result.CurrentVersion?.Ver, result.LatestVersion?.Ver,
                    result.PendingDownloads?.Count ?? 0, versionKnown, paused));
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Notif sweep update-check failed for '{profile.Id}': {ex.Message}");
            }

            // --- New-translation check for this mod (the server's list already said it) ---
            if (feed != null) continue;
            try
            {
                var (index, results) = await FetchTranslationIndexAsync(svc);
                if (index != null)
                    await Dispatcher.InvokeAsync(() =>
                        NotifyNewTranslations(profile, index, results.All(r => r.Reachable)));
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Notif sweep translation-check failed for '{profile.Id}': {ex.Message}");
            }
        }

        // Mods found behind above are updated by themselves when the player asked for that.
        if (_autoUpdateBehind.Count > 0) ScheduleAutoUpdate(TimeSpan.FromSeconds(30));

        // The central feed only knows each mod's OWN translations. The sources the player added
        // are launcher-wide, so each is read ONCE here and its packs handed to every installed
        // mod they were made for — that is what makes a followed translator's new version ring
        // for a mod that isn't the one on screen.
        if (feed != null && whole)
        {
            try
            {
                await NotifyFromAddedSourcesAsync(activeId);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Notif sweep added-sources check failed: {ex.Message}");
            }
        }
    }

    /// <summary>The launcher version GitHub was last asked about because the feed named it.</summary>
    private string? _askedAboutLauncher;

    /// <summary>
    /// The feed says there is a newer launcher: ask GitHub now instead of at the next half hour. Only
    /// GitHub's answer shows anything (<see cref="FeedNews.NewerLauncher"/>).
    /// </summary>
    private async Task MaybeAskAboutLauncherAsync(NotificationFeedLauncher? said)
    {
        if (_launcherCheckInFlight
            || !FeedNews.NewerLauncher(said, LauncherUpdateService.CurrentInformationalTag, _askedAboutLauncher)
            || !Services.LauncherUpdateGate.ShouldCheckPeriodically(_config.CheckUpdatesOnStartup,
                ConnectivityState.IsOffline, _pendingLauncherUpdate != null,
                _isGameRunning || MultiplayerView.IsGameRunning)) return;
        DiagnosticLog.Write($"The notification server knows of launcher {said!.Version} - asking GitHub.");
        await CheckForLauncherUpdateAsync();
        if (!_lastLauncherCheckFailed) _askedAboutLauncher = said.Version;
    }

    /// <summary>
    /// The sweep's pass over the translation sources the player added (see its caller). Reads
    /// each once, then lets every installed, translation-taking mod other than the active one
    /// pick out its own packs.
    /// </summary>
    private async Task NotifyFromAddedSourcesAsync(string activeId)
    {
        var mods = new List<(ModProfile Profile, UpdateService Svc)>();
        foreach (var profile in ModRegistry.All)
        {
            if (profile.IsStockGame || profile.Translations == null) continue;
            if (string.Equals(profile.Id, activeId, StringComparison.OrdinalIgnoreCase)) continue;
            if (!_config.Mods.TryGetValue(profile.Id, out var st) || string.IsNullOrEmpty(st.InstallPath)) continue;
            mods.Add((profile, new UpdateService(_config, profile)));
        }
        if (mods.Count == 0) return;

        var added = mods[0].Svc.EffectiveTranslationSources().OnlyUnofficial();
        if (added.IsEmpty) return;

        var results = await new TranslationRegistryService().FetchSourcesAsync(added);
        foreach (var (profile, _) in mods)
        {
            var index = new TranslationIndex { Translations = TranslationSourceGrouping.BuildForMod(results, profile.Id) };
            await Dispatcher.InvokeAsync(() => NotifyNewTranslations(profile, index, lookIsComplete: false));
        }
    }

    /// <summary>
    /// Resolves the notification-feed URL from config. Empty → the launcher's
    /// built-in default; <c>"none"</c> → opt-out (returns null, caller falls back
    /// to the per-mod GitHub checks); any other value → that URL. Mirrors
    /// <see cref="RefreshCatalogAsync"/>'s repo resolution.
    /// </summary>
    private string? ResolveNotificationFeedUrl()
    {
        const string defaultUrl = "https://wol-notify.duckdns.org/manifest";
        var raw = _config.NotificationFeedUrl;
        if (string.IsNullOrEmpty(raw)) return defaultUrl;
        if (string.Equals(raw, "none", StringComparison.OrdinalIgnoreCase)) return null;
        return raw;
    }

    /// <summary>
    /// Applies one mod's central-feed entry: raises a deduped "update available"
    /// item when the feed's latest version differs from the locally-cached
    /// installed version (<see cref="ModState.LastKnownVersion"/>), and diffs the
    /// feed's translation keys against the per-mod baseline. Reuses the exact same
    /// <see cref="MaybeNotifyUpdateAvailable"/> + dedup paths as the GitHub
    /// fallback — only the data source differs. Must run on the UI thread (touches
    /// the bound notification collection).
    /// </summary>
    private void ApplyFeedToMod(ModProfile profile, ModState state, NotificationFeed feed)
    {
        if (!feed.Mods.TryGetValue(profile.Id, out var entry) || entry == null) return;

        // Update availability. We only know the installed version from the cache;
        // an empty LastKnownVersion (never detected) is "unknown" and must NOT bell
        // — mirrors MaybeNotifyUpdateAvailable's versionKnown gate (a fresh/unknown
        // install is not an "update"). The server can't compute pending-patch
        // counts, so pass 0: the version-difference check carries the signal.
        var installed = state.LastKnownVersion;
        bool versionKnown = !string.IsNullOrEmpty(installed);
        var pinned = state.PinnedVersion;
        bool paused = !string.IsNullOrEmpty(pinned)
            && string.Equals(pinned, installed, StringComparison.OrdinalIgnoreCase);
        // The server knows stable versions only: a copy that receives the test ones asks GitHub itself.
        if (!TestChannel.On(profile, state))
            MaybeNotifyUpdateAvailable(profile, installed, entry.LatestVersion, 0, versionKnown, paused);

        NotifyTranslationsOfFeed(profile, state, entry);
    }

    /// <summary>
    /// Feed-sourced sibling of <see cref="NotifyNewTranslations"/>. Seeds the baseline silently on
    /// the first fetch for a mod; afterwards bells each genuinely new pack, once whichever of its
    /// two names it was known by (<see cref="FeedNews.Translations"/>).
    /// </summary>
    private void NotifyTranslationsOfFeed(ModProfile profile, ModState state, NotificationFeedMod entry)
    {
        var packs = FeedNews.Translations(entry, state.NotifiedTranslationKeys, state.TranslationVersionBaselineSeeded);
        foreach (var pack in packs.Ring)
            _notifications.RaiseNewTranslation(profile.Id, pack.Names[0], pack.Id,
                NoticeText.Of("NotifNewTranslationTitle"), FeedNews.SayTranslation(profile.DisplayName, pack));

        var alsoKnown = packs.Quietly.Concat(packs.Ring.SelectMany(p => p.Names.Skip(1))).ToList();
        if (alsoKnown.Count == 0) return;
        state.NotifiedTranslationKeys.AddRange(alsoKnown);
        NotificationCenter.TrimTranslationKeys(state);
        PersistConfigInBackground();
    }

    /// <summary>
    /// Pulls the community mods catalog at startup — runs alongside
    /// <see cref="CheckAsync"/>, <see cref="CheckForLauncherUpdateAsync"/>,
    /// and <see cref="RefreshTranslationIndexAsync"/> in
    /// <c>Task.WhenAll</c>, so the four together take only as long as the
    /// slowest of the lot.
    ///
    /// Resolves the repo to query from <c>launcher-config.json</c>:
    ///   * empty / unset → use the launcher's default catalog
    ///                     (<c>Gorgorito12/aoe3-mods-catalog</c>).
    ///   * <c>"none"</c>  → opt-out, skip the fetch entirely. Lets a user
    ///                     disable the catalog without un-shipping the
    ///                     field from their config.
    ///   * <c>"owner/repo"</c> → use that repo (forks, mirrors, private
    ///                     test catalogs).
    ///
    /// Failures are swallowed inside
    /// <see cref="ModRegistry.RefreshFromCatalogAsync"/> — the launcher
    /// always falls back to the built-in mods, so this method never
    /// throws and never blocks the UI on a bad network.
    /// </summary>
    private async Task RefreshCatalogAsync(bool force = false)
    {
        // Shared with the startup cache prime (ModRegistry.PrimeFromCache) so both
        // always target the same catalog — see ResolveCatalogRepo.
        var repo = ModRegistry.ResolveCatalogRepo(_config.ModsCatalogRepo);

        await ModRegistry.RefreshFromCatalogAsync(repo, force: force);
        // BEFORE MaybeNotifyNewMods: a renamed mod reaches the notification ledger
        // under its new id, so migrating afterwards would bell the user about a "new
        // mod in the catalog" that is the one they already have installed. This is
        // also the path that catches a rename first seen by a background refresh —
        // the startup call only sees whatever the cache already held.
        _config.ApplyModRenames(ModRegistry.All);
        MaybeNotifyNewMods();
        if (force)
            _lastCatalogRefreshUtc = DateTime.UtcNow;
        NoteCatalogHeld();
    }

    /// <summary>Remembers which commit the copy on disk is, so the next session does not read it again.</summary>
    private void NoteCatalogHeld()
    {
        if (_catalogSignal.HeldAfter(ModRegistry.LastFetch) is not { } commit
            || string.Equals(commit, _config.CatalogCommit, StringComparison.Ordinal)) return;
        _config.CatalogCommit = commit;
        PersistConfigInBackground();
    }

    /// <summary>
    /// Raises a bell item for each community mod that has newly appeared in the
    /// catalog since the last refresh. The FIRST fetch silently baselines every
    /// currently-known mod (so the whole existing catalog doesn't flood the bell);
    /// afterwards only genuinely-new ids bell. The detect-only stock game is excluded;
    /// the WoL built-in is caught by the first-run baseline. Never throws.
    /// </summary>
    /// <summary>
    /// Bell anything the project has published that this launcher has not already shown.
    ///
    /// <para>The whole point of the feature: instead of asking players to remember to go and read
    /// a Discord, the launcher brings the notice to them and the link carries the detail.</para>
    ///
    /// <para><b>The baseline seed is what makes it bearable.</b> The first read must record
    /// everything already published WITHOUT belling it, or the day somebody installs the launcher
    /// they are handed the entire back catalogue at once. Same rule the catalog listing and the
    /// translation index each had to learn.</para>
    /// </summary>
    private void MaybeNotifyAnnouncements(NotificationFeed feed)
    {
        try
        {
            // Seed on the FIRST successful read of the feed, WITH OR WITHOUT announcements in
            // it. Gating the seed on there being something to seed was a real bug: the file
            // ships empty, so every launcher saw zero, returned early, and the marker was never
            // written — and the day the first announcement was published the seed finally ran,
            // swallowed it as "the backlog", and it reached nobody. The one that matters most,
            // since it is the one announcing the feature.
            // The news of a version this launcher does not have yet is left out of the seed, or it
            // would be missing the day the player updates to it.
            var running = LauncherUpdateService.CurrentInformationalTag;
            if (_notifications.SeedAnnouncementBaseline(
                    FeedNews.ForThisVersion(feed.Announcements, running).Select(a => a.Id))) return;

            foreach (var (a, desktop) in FeedNews.Announcements(
                         feed.Announcements, _config.NotifiedAnnouncementIds, running))
                _notifications.RaiseAnnouncement(a.Id,
                    NoticeText.InEach(a.Title, a.TitleEs), NoticeText.InEach(a.Body, a.BodyEs),
                    a.Url, quietly: !desktop);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Announcement notification sweep failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Bell a patch published for a catalog mod this launcher does NOT have installed.
    ///
    /// <para>The installed ones are already covered: the active mod live through
    /// <see cref="ApplyCheckResult"/>, the rest through <see cref="ApplyFeedToMod"/> in the
    /// sweep's own loop. That loop skips anything with no install path, which is correct for
    /// an "update available" — there is nothing to update — but it also meant a mod shipping
    /// a patch was silent for everyone who had not installed it yet.</para>
    ///
    /// <para><b>The baseline seed is not optional.</b> The first read records every mod's
    /// current version WITHOUT belling; otherwise the day somebody installs the launcher they
    /// are handed the whole catalog at once. Same rule the announcements and the catalog
    /// listing each had to learn.</para>
    ///
    /// <para>Rides the central feed only. The per-mod GitHub fallback exists for installed
    /// mods and costs one API call each; spending that budget on mods the player does not
    /// have would be the wrong trade, so when the feed is down this simply says nothing.</para>
    /// </summary>
    private void MaybeNotifyCatalogPatches(NotificationFeed feed)
    {
        try
        {
            if (feed.Mods == null || feed.Mods.Count == 0) return;

            // What the feed actually knows a version for. An entry the server could not
            // resolve arrives as an empty string, and that is "no answer", not "no version" —
            // belling it would announce a release nobody published.
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in ModRegistry.All)
            {
                if (profile.IsStockGame) continue;
                if (!feed.Mods.TryGetValue(profile.Id, out var entry) || entry == null) continue;
                if (string.IsNullOrWhiteSpace(entry.LatestVersion)) continue;
                known[profile.Id] = entry.LatestVersion;
            }
            if (known.Count == 0) return;

            // First ever read: record everything, bell nothing.
            if (_notifications.SeedCatalogVersionBaseline(known)) return;

            foreach (var pair in known)
            {
                var profile = ModRegistry.Find(pair.Key);
                if (profile == null) continue;

                // Installed mods keep their entry current but never bell here — they have
                // their own update path. Letting the entry go stale would fire a patch
                // notice the moment the player uninstalled them.
                bool installed = !string.IsNullOrEmpty(_config.GetState(profile.Id).InstallPath);

                _notifications.RaiseModPatch(
                    profile.Id,
                    pair.Value,
                    NoticeText.Of("NotifModPatchTitle"),
                    NoticeText.Of("NotifModPatchBody", profile.DisplayName, pair.Value),
                    record: !installed);
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Catalog patch notification sweep failed: {ex.Message}");
        }
    }

    private void MaybeNotifyNewMods()
    {
        try
        {
            // Community mods only (IsBuiltIn excludes both WoL and the stock aoe3-tad).
            var community = ModRegistry.All.Where(p => !ModRegistry.IsBuiltIn(p.Id)).ToList();
            // Skip on a failed/empty catalog fetch (only built-ins present). Seeding the
            // baseline now would make EVERY community mod bell as "new" once the real
            // catalog loads later — wait until the catalog actually returned mods.
            if (community.Count == 0) return;
            // First real fetch → silently baseline the whole existing catalog; nothing bells.
            if (_notifications.SeedCatalogBaseline(community.Select(p => p.Id))) return;
            foreach (var p in community)
            {
                _notifications.RaiseNewMod(
                    p.Id,
                    NoticeText.Of("NotifNewModTitle"),
                    NoticeText.Of("NotifNewModBody", p.DisplayName));
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"New-mod notification sweep failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Opens the styled apply-translation dialog. The dialog handles the
    /// full lifecycle (download progress + compatibility check + apply +
    /// inline error display) with no separate MessageBox popups, matching
    /// the rest of the launcher's dark theme.
    /// </summary>
    private void ApplyTranslationAsync(TranslationIndexEntry entry)
    {
        if (_isBusy) return;
        if (string.IsNullOrEmpty(_updateService.InstallPath))
        {
            SetStatus(Strings.Get("StatusNotInstalled"));
            return;
        }

        // Own the popups with whichever window the user is actually looking at:
        // the (non-modal) ModPropertiesDialog when it's open, else MainWindow.
        // Otherwise a modal owned by MainWindow opens BEHIND the Properties dialog
        // and looks like a freeze (everything disabled, nothing visible).
        System.Windows.Window owner = _modPropertiesDialog ?? (System.Windows.Window)this;

        // A mod with no Translations block declares no file a pack may replace. The
        // Language tab still lists any pack sitting on disk, so refuse here rather
        // than let one fall back to another mod's covered files.
        if (_updateService.Profile.Translations == null)
        {
            SetStatus(Strings.Get("StatusLangNotSupported"));
            return;
        }

        // Guard: never apply a pack made for a DIFFERENT mod (it would overwrite
        // this mod's files with another's). Legacy packs (no targetMod) are allowed.
        if (!Models.TranslationCompat.TargetModMatches(entry.TargetMod, _updateService.Profile.Id))
        {
            ThemedConfirmDialog.Notice(owner,
                Strings.Get("TranslationWrongModTitle"),
                Strings.Format("TranslationWrongModBody",
                    entry.Name, entry.TargetMod, _updateService.Profile.DisplayName),
                ConfirmTone.Caution);
            return;
        }

        // Applying a translation WRITES into the install folder (data\ + the
        // translations\_originals\ snapshot). Under asInvoker a protected non-Steam
        // folder (Program Files) needs elevation first; a Steam/user folder is
        // writable so this never prompts.
        if (!EnsureInstallWritableOrElevate(_updateService.InstallPath)) return;

        var translations = TranslationService.ForProfile(_updateService.InstallPath, _updateService.Profile);
        var registry = new TranslationRegistryService();

        var dialog = new TranslationApplyDialog(
            entry,
            _updateService.CurrentVersion?.Ver,
            _updateService.Profile.Id,
            translations,
            registry)
        {
            Owner = owner,
        };

        if (dialog.ShowDialog() == true && dialog.AppliedSuccessfully)
        {
            // WHICH pack is on disk, recorded by what identifies it: the version text can't
            // (two packs both say "1.1") and the id can't either (two translators can offer
            // the same language). The hash and the source can.
            _config.GetActiveState().SetActiveTranslation(
                entry.Id, entry.Version, dialog.AppliedContentHash, entry.SourceKey);
            _config.Save();
            SetStatus(dialog.ShadowingFiles.Count == 0
                ? Strings.Format("StatusLangApplied", entry.Name)
                : Strings.Format("StatusLangAppliedShadowed", entry.Name,
                    string.Join(", ", dialog.ShadowingFiles.Select(f => f.Replace('/', '\\')))));
            // Rebuild the cards so the just-applied pack shows as active without
            // needing to close and reopen the Properties dialog.
            _modPropertiesDialog?.RefreshLanguageTab();
        }
    }

    /// <summary>
    /// Reverts the install to canonical English by copying every file in the
    /// snapshot back over the live data folder. No download needed.
    /// </summary>
    private async void RevertToEnglish()
    {
        if (_isBusy) return;
        var installPath = _updateService.InstallPath;
        if (string.IsNullOrEmpty(installPath)) return;
        var activeState = _config.GetActiveState();
        var activeId = activeState.ActiveTranslationId;
        if (string.IsNullOrEmpty(activeId)) return; // already EN

        // The mod's own covered files — without them the service falls back to WoL's list and
        // would check and restore the wrong files for any other mod.
        var profile = _updateService.Profile;
        RevertOutcome outcome;
        try
        {
            outcome = await Task.Run(() =>
                TranslationService.ForProfile(installPath, profile).RevertOrConfirmEnglish(activeId));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Revert to English failed: {ex.Message}");
            outcome = RevertOutcome.Failed;
        }

        if (outcome != RevertOutcome.Failed)
        {
            // AlreadyEnglish: there was no backup to copy, but the disk proved the pack isn't
            // applied — the game already IS in English and only the launcher's note was wrong.
            activeState.ClearActiveTranslation();
            _config.Save();
            SetStatus(Strings.Get(outcome == RevertOutcome.Reverted
                ? "StatusLangRevertedToEnglish"
                : "StatusLangAlreadyEnglish"));
            _modPropertiesDialog?.RefreshLanguageTab();
        }
        else
        {
            // Owned by the window the player is looking at, or it opens behind Properties.
            ThemedConfirmDialog.Notice((System.Windows.Window?)_modPropertiesDialog ?? this,
                Strings.Get("DlgLangApplyFailedTitle"),
                Strings.Get("DlgLangRevertFailedBody"),
                ConfirmTone.Caution);
        }
    }

    /// <summary>
    /// Manually re-checks the server for new patches. Same flow as the
    /// automatic check on startup — refreshes version info, pending
    /// downloads, and the UI's Update / Install button state.
    /// </summary>
    private async void MenuCheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        // "Check for updates" must mean a real check, not a cache replay.
        InvalidateActiveModCheckCache();
        await CheckAsync();
    }

    /// <summary>Helper for opening a folder in Windows Explorer.</summary>
    private static void OpenFolderInExplorer(string folder)
    {
        try
        {
            Services.HarnessMode.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Failed to open folder '{folder}': {ex.Message}");
        }
    }

    /// <summary>
    /// Opens the styled restore dialog so the user can pick a specific
    /// backup to restore. The dialog handles the swap; we just surface
    /// the resulting status text in the main window.
    /// </summary>
    private void MenuRestoreUserData_Click(object sender, RoutedEventArgs e)
        => RestoreUserDataCore();

    /// <summary>
    /// Restore flow shared by the gear menu and the Properties USER DATA tab.
    /// Returns the localized result line for the tab's inline hint (null =
    /// no backups / user cancelled the picker).
    /// </summary>
    private string? RestoreUserDataCore()
    {
        if (_isBusy) return null;

        var userDataFolderName = UserDataService.ResolveFolderName(_updateService.Profile, _config);
        if (string.IsNullOrEmpty(userDataFolderName)) return null;

        var backups = UserDataService.ListBackups(userDataFolderName);
        if (backups.Count == 0)
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgRestoreNoBackupsTitle"),
                Strings.Get("DlgRestoreNoBackupsBody"),
                ConfirmTone.Info);
            return null;
        }

        var dialog = new UserDataRestoreDialog(backups, userDataFolderName)
        {
            Owner = _modPropertiesDialog ?? (Window)this,
        };
        if (dialog.ShowDialog() != true) return null;
        if (dialog.RestoredBackup == null) return null;

        if (!string.IsNullOrEmpty(dialog.PreviousDataSnapshotPath))
        {
            SetStatus(Strings.Format("StatusRestoreSuccessWithSnapshot",
                Path.GetFileName(dialog.RestoredBackup.Path),
                Path.GetFileName(dialog.PreviousDataSnapshotPath)));
        }
        else
        {
            SetStatus(Strings.Format("StatusRestoreSuccess",
                Path.GetFileName(dialog.RestoredBackup.Path)));
        }
        return Strings.Format("ModPropRestoreDone",
            Path.GetFileName(dialog.RestoredBackup.Path));
    }

    /// <summary>
    /// Opens the user-data folder in Explorer. If the active folder doesn't
    /// exist, falls back to the parent My Games folder so backups stay
    /// reachable.
    /// </summary>
    private void MenuOpenUserDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var userDataFolderName = UserDataService.ResolveFolderName(_updateService.Profile, _config);
        if (string.IsNullOrEmpty(userDataFolderName)) return;

        var folder = UserDataService.GetUserDataFolder(userDataFolderName);
        if (string.IsNullOrEmpty(folder)) return;

        try
        {
            var target = Directory.Exists(folder)
                ? folder
                : Path.GetDirectoryName(folder) ?? folder;
            if (!Directory.Exists(target)) return;

            Services.HarnessMode.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Failed to open user-data folder: {ex.Message}");
        }
    }

    /// <summary>
    /// Manually backs up the active user-data folder. Same operation as the
    /// post-install alert, but available on demand from the gear menu.
    /// </summary>
    private void MenuCreateBackupNow_Click(object sender, RoutedEventArgs e)
        => CreateUserDataBackupCore();

    /// <summary>
    /// Backup flow shared by the gear menu and the Properties USER DATA tab.
    /// Returns the localized result line for the tab's inline hint (null =
    /// cancelled / nothing to back up / failed — those paths already told
    /// the user via their own message boxes).
    /// </summary>
    private string? CreateUserDataBackupCore()
    {
        if (_isBusy) return null;

        var userDataFolderName = UserDataService.ResolveFolderName(_updateService.Profile, _config);
        if (string.IsNullOrEmpty(userDataFolderName)) return null;

        if (!UserDataService.HasExistingUserData(userDataFolderName))
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgBackupNothingTitle"),
                Strings.Format("DlgBackupNothingBody", _updateService.Profile.DisplayName),
                ConfirmTone.Info);
            return null;
        }

        // Over the window it was pressed in: the mod settings hide this one.
        if (!ThemedConfirmDialog.Ask(_modPropertiesDialog ?? (Window)this,
                Strings.Get("DlgBackupConfirmTitle"),
                Strings.Format("DlgBackupConfirmBody", _updateService.Profile.DisplayName),
                Strings.Get("ModPropCreateBackup"), Strings.Get("BtnCancel")))
            return null;

        var path = UserDataService.BackupUserData(userDataFolderName);
        if (string.IsNullOrEmpty(path))
        {
            ThemedConfirmDialog.Notice(this,
                Strings.Get("DlgUserDataAlertBackupFailedTitle"),
                Strings.Get("DlgUserDataAlertBackupFailedBody"),
                ConfirmTone.Caution);
            return null;
        }

        SetStatus(Strings.Format("StatusUserDataBackedUp", path));
        return Strings.Format("ModPropBackupDone", Path.GetFileName(path));
    }

    /// <summary>
    /// Developer preview of the uninstall and antivirus windows with fabricated data
    /// (<c>--preview-uninstall</c>, <c>--preview-antivirus</c>). Both only paint: the plan
    /// shown is built by hand and never run, and the antivirus answer is discarded.
    /// </summary>
    private void PreviewFileDialogs()
    {
        var profile = _updateService.Profile;
        const string copy = @"D:\Games\Wars of Liberty (2)";
        if (App.PreviewUninstall is { } u)
        {
            var plan = u.ToLowerInvariant() switch
            {
                "overlay" => new UninstallPlan(UninstallMode.Valid, @"C:\Program Files (x86)\Steam\steamapps\common\Age Of Empires 3\bin", 552, 0, OverlayOnly: true),
                "invalid" => new UninstallPlan(UninstallMode.NotAValidInstall, copy, 0, 0),
                "base" => new UninstallPlan(UninstallMode.NotAValidInstall, @"C:\Program Files (x86)\Steam\steamapps\common", 0, 0, ContainsBaseGame: true),
                "nothing" => new UninstallPlan(UninstallMode.NothingToDo, copy, 0, 0),
                "userdata" => new UninstallPlan(UninstallMode.Valid, copy, 65057, 4130, UserDataFileCount: 12),
                _ => new UninstallPlan(UninstallMode.Valid, copy, 65057, 4130),
            };
            bool isCopy = u.Equals("copy", StringComparison.OrdinalIgnoreCase);
            new UninstallDialog(plan, profile.DisplayName, profile.InstallProbeFile,
                UserDataService.ResolveFolderName(profile, _config),
                copyLabel: "", otherCopies: isCopy || u == "valid" ? 2 : 0, isCopy: isCopy)
            { Owner = this }.ShowDialog();
        }
        if (App.PreviewAntivirus is { } a)
        {
            const string folder = @"C:\Program Files (x86)\Steam\steamapps\common\Age Of Empires 3\Wars of Liberty (4)";
            if (a.Equals("blocked", StringComparison.OrdinalIgnoreCase))
                AntivirusExclusionDialog.ShowBlocked(this, @"AI3\wolai.upl", folder);
            else
                AntivirusExclusionDialog.ShowNotice(this, profile.DisplayName, @"AI3\wolai.upl",
                    a.Equals("notice-one", StringComparison.OrdinalIgnoreCase) ? "" : folder, out _);
        }
    }

    private async void UninstallMenuItem_Click(object sender, RoutedEventArgs e)
        => await UninstallActiveAsync(owner: null);

    /// <summary>Uninstalls the ACTIVE copy. <paramref name="owner"/> is the window the
    /// uninstall dialog opens over — the mod Properties window when it was pressed there, so
    /// that window can stay open instead of closing to make room.</summary>
    internal async Task UninstallActiveAsync(Window? owner)
    {
        if (_isBusy) return;
        // Never uninstall the stock base game — it's the user's own AoE3
        // install, and uninstall is a blanket recursive delete. The gear
        // dialog hides this for stock; this is the defence-in-depth guard.
        if (_updateService.Profile.IsStockGame) return;
        if (string.IsNullOrEmpty(_updateService.InstallPath))
        {
            SetStatus(Strings.Get("StatusNotInstalled"));
            return;
        }

        await RunUninstallAsync(_updateService.Profile, _updateService.InstallPath, copyInstallId: null, owner);
    }

    /// <summary>
    /// "Uninstall…" on a copy that is NOT the active one (Mod Properties → LOCAL FILES).
    /// Deliberately not a second way to delete: it builds the SAME plan for that copy's
    /// folder, opens the SAME dialog, runs the SAME service, and on success only forgets the
    /// registration — the plan is what refuses a folder that is not this mod or that holds
    /// the base game.
    /// </summary>
    internal async Task UninstallCopyAsync(ModProfile profile, string installId, Window? owner = null)
    {
        if (_isBusy || profile.IsStockGame) return;
        var copy = _config.GetState(profile.Id).OtherInstalls
            .FirstOrDefault(i => string.Equals(i.Id, installId, StringComparison.Ordinal));
        if (copy == null || string.IsNullOrWhiteSpace(copy.InstallPath)) return;
        await RunUninstallAsync(profile, copy.InstallPath, installId, owner);
    }

    /// <param name="copyInstallId">Null for the active copy. Otherwise the registered copy
    /// being removed: the per-mod state is left alone and only that registration is
    /// forgotten afterwards.</param>
    private async Task RunUninstallAsync(ModProfile profile, string installPath, string? copyInstallId,
        Window? owner = null)
    {
        bool isCopy = copyInstallId != null;
        // Opened from the Properties window: the dialog (and any elevation prompt) belongs to
        // it, so it appears over it rather than behind it on the main window.
        Window dialogOwner = owner is { IsLoaded: true } ? owner : this;
        if (!EnsureGameNotRunning()) return;

        var uninstaller = new UninstallService();
        var plan = uninstaller.Plan(profile, installPath);

        // How many OTHER copies survive this, so the dialog may say so — it must not
        // promise "your other copies are not touched" without knowing there are any.
        var state = _config.GetState(profile.Id);
        int otherCopies = isCopy
            ? state.OtherInstalls.Count - 1 + (string.IsNullOrEmpty(state.InstallPath) ? 0 : 1)
            : state.OtherInstalls.Count;

        var dialog = new UninstallDialog(
            plan,
            profile.DisplayName,
            profile.InstallProbeFile,
            UserDataService.ResolveFolderName(profile, _config),
            copyLabel: CopyDisplayLabel(null, installPath),
            otherCopies: Math.Max(0, otherCopies),
            isCopy: isCopy)
        {
            Owner = dialogOwner
        };
        if (dialog.ShowDialog() != true) return;
        if (Services.HarnessMode.Block($"uninstall {profile.Id} {installPath}")) return;

        if (plan.Mode != UninstallMode.Valid)
            return;

        // ---- Permission check ----
        // Uninstall is a blanket recursive delete of the install folder. When
        // that folder lives under a protected location (e.g. Program Files),
        // deleting it needs admin. The launcher runs un-elevated (asInvoker),
        // so probe first and, if we can't write there, elevate on demand —
        // the SAME pattern install already uses. Steam-library installs are
        // usually already user-writable, so this prompt won't fire for them.
        if (!ElevationService.CanWriteTo(installPath))
        {
            DiagnosticLog.Write(
                $"Cannot write to install folder '{installPath}'. " +
                "Prompting user to relaunch elevated for uninstall.");

            // The fresh elevated instance starts un-busy and the user re-runs Uninstall there
            // (no auto-resume argument), which the prompt says.
            RelaunchElevatedForFolder(installPath, profile, resumeArguments: null, owner: dialogOwner);
            return;
        }

        SetBusy(true);
        StartProgressPanel(
            ProgressOperation.Uninstall,
            title: Strings.Format("ProgressTitleUninstalling", profile.DisplayName),
            subtitle: Strings.Get("ProgressSubRemoving"),
            bar1Label: "ProgressBarProcess",
            bar2Label: "ProgressBarCleanup");
        SetStatus(Strings.Format("StatusUninstalling", profile.DisplayName));

        // The uninstall service emits a single "Pct/Step" tuple per phase.
        // Map to the two bars: top bar follows the percentage, bottom bar
        // tracks the same so the user sees both filling in tandem (the
        // service doesn't have separate process vs cleanup metrics, but
        // showing two bars matches the rest of the operation panels).
        var progress = new Progress<(double Pct, string Step)>(p =>
        {
            ProgressPanelControl.PatchProgress.Value = p.Pct;
            ProgressPanelControl.OverallProgress.Value = p.Pct;
            ProgressPanelControl.PatchBytesText.Text = $"{p.Pct:0}%";
            ProgressPanelControl.OverallBytesText.Text = $"{p.Pct:0}%";
            ProgressPanelControl.ProgressSubtitleText.Text = p.Step;
            SetStatus(p.Step);
        });

        try
        {
            var result = await uninstaller.UninstallAsync(
                profile, plan, dialog.Options, progress);

            // A copy that is not the active one: forget only that registration. The
            // active copy, its version and its translation are not this operation's.
            if (isCopy && result.Success)
            {
                if (_config.GetState(profile.Id).RemoveInstall(copyInstallId!))
                    _config.Save();
                DiagnosticLog.Write($"Uninstall: removed copy '{installPath}' and forgot its registration.");
            }
            // After removing the ACTIVE copy: if the mod has OTHER registered
            // copies, promote the first to active (the uninstall only removed the
            // active copy's folder/overlay; the other copies on disk are intact).
            // Otherwise clear the saved path so re-detection runs from scratch.
            else if (!isCopy && result.Success)
            {
                // The state of the mod that was UNINSTALLED, not of the displayed one.
                // GetActiveState() resolves through GetActiveProfile(), whose fallback to
                // WoL is documented as reachable — a saved community-mod id does not resolve
                // until the catalog cache is primed — and ActiveModId is not rewritten to
                // that fallback, so the two can diverge. In that window this block cleared
                // the WRONG mod's state. Not what caused the incident this method was
                // hardened for (the ids agreed), but the same class of mistake: an identity
                // assumed rather than checked.
                var st = _config.GetState(profile.Id);
                if (st.OtherInstalls.Count > 0)
                {
                    var next = st.OtherInstalls[0];
                    st.OtherInstalls.RemoveAt(0);
                    st.AdoptInstall(next); // promote a remaining copy to active
                    DiagnosticLog.Write(
                        $"Uninstall: promoted remaining copy '{next.InstallPath}' to active.");
                }
                else
                {
                    // The whole install, not just its path. LastKnownVersion had never been
                    // cleared by ANY code path, so a mod later mis-detected in somebody
                    // else's folder came back wearing a version chip and an Update button
                    // built out of a version it no longer had — the reported symptom. See
                    // ClearInstallState for what deliberately survives.
                    st.ClearInstallState();
                }
                _config.GameExecutable = "";
                _config.Save();
            }

            if (result.Success)
            {
                SetStatus(Strings.Format(
                    "StatusUninstallSuccess",
                    profile.DisplayName, result.FilesDeleted));
                // Sound only, no bell item: the user asked for this and is watching it
                // happen, so a history entry would be noise — the same reasoning that
                // keeps room notifications out of the bell.
                Services.SoundService.PlaySuccess();
                // Uninstall: nothing to play, nothing to open — just Close.
                ShowProgressCompleted("ProgressTitleCompleted",
                    Strings.Format(
                        "StatusUninstallSuccess",
                        profile.DisplayName, result.FilesDeleted));
            }
            else
            {
                SetStatus(Strings.Format("StatusUninstallPartial", result.Errors.Count));
                foreach (var err in result.Errors)
                    DiagnosticLog.Write($"  uninstall error: {err}");
                ShowProgressError(Strings.Format("StatusUninstallPartial", result.Errors.Count));
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Uninstall failed: {ex}");
            SetStatus($"Uninstall failed: {ex.Message}");
            ShowProgressError(ex.Message);
        }
        finally
        {
            SetBusy(false);
            if (isCopy)
            {
                // The active copy is untouched; only the copy chip and the list change.
                RefreshActiveModBanner();
                _modPropertiesDialog?.RefreshData();
            }
            else
            {
                // Re-check so the UI flips back to "Install" mode
                InvalidateActiveModCheckCache();
                await CheckAsync();
                // The Properties window may have stayed open through it; show the new state.
                _modPropertiesDialog?.RefreshData();
            }
        }
    }
}
