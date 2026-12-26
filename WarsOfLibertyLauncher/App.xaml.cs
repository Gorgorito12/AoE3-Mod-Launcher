using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace WarsOfLibertyLauncher;

public partial class App : System.Windows.Application
{
    // App-level startup applies HiDPI-friendly rendering settings AND a
    // maximize-respects-taskbar fix to every Window in the launcher.
    //
    // -- HiDPI text crispness ----------------------------------------
    //
    // The problem: on Windows displays scaled above 100% (the default on
    // most modern laptops — 125% or 150%), WPF's defaults produce visibly
    // blurry text and slightly fuzzy borders because:
    //   • UseLayoutRounding defaults to false, so a 50-logical-pixel
    //     element at 125% DPI scale lands on physical pixel 62.5 — and
    //     ClearType antialiasing smudges that fractional position into a
    //     blur instead of rendering crisply at integer pixels.
    //   • TextFormattingMode defaults to Ideal (typographically pretty
    //     at every scale, but soft-looking for small UI text) instead of
    //     Display (snapped to the target pixel grid, optimal for UI).
    //   • TextRenderingMode + TextHintingMode default to Auto, which can
    //     pick non-ClearType paths on some configurations.
    //
    // Three of the launcher's Windows (MainWindow, RadminAssistantWindow,
    // ModPropertiesDialog) already set TextOptions on their XAML root, but
    // none of them set UseLayoutRounding, and the other 14 dialogs set
    // neither. Rather than copy-paste four attribute lines into 17 XAML
    // files — and remember to add them to every future Window — we hook
    // a routed-event class handler for Window.Loaded and apply the
    // settings programmatically. This catches every Window subclass
    // uniformly, current and future, without per-XAML maintenance.
    //
    // -- Rounded corners on Windows 11 -------------------------------
    //
    // The problem: WPF Windows with WindowStyle="None" + custom
    // WindowChrome paint hard 90-degree corners. Modern Windows 11
    // apps (Discord, VS Code, Settings) all have softly rounded
    // corners — a regular OS window gets them automatically, but
    // chrome-less windows opt out and look dated next to them.
    //
    // Fix: call DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE,
    // DWMWCP_ROUND) on the HWND. This is the OS-level API Windows 11
    // exposes for exactly this case — DWM clips the window surface to
    // a rounded rectangle (and rounds the drop shadow to match) at
    // the compositor, no WPF transparency tricks, no extra paint
    // cost, no loss of Aero Snap. The OS desktop shows through the
    // corner cut-outs, exactly like any native Windows 11 window.
    //
    // Graceful degradation: the attribute id (33) is unknown on
    // Windows 10 and earlier, where DwmSetWindowAttribute simply
    // returns an error HRESULT and the call is a silent no-op.
    // We ignore the return value — corners just stay square.
    //
    // -- Maximize respects the taskbar -------------------------------
    //
    // The problem: WPF Windows with WindowStyle="None" + custom
    // WindowChrome (MainWindow + LauncherSettings + ModProperties +
    // LobbyWindow all use this recipe) cover the ENTIRE monitor when
    // maximised, including the Windows taskbar. The user sees the
    // launcher chrome eat the system tray, start button and clock.
    //
    // Cause: when Windows asks "how big should this window get when
    // maximised?" (the WM_GETMINMAXINFO message), it normally clamps
    // to the work area (monitor minus taskbar) for regular windows.
    // For WindowStyle="None" + WindowChrome it defaults to the full
    // monitor rectangle — the "I'm doing my own chrome, I'll take the
    // whole thing" mode — which is wrong for app windows that want
    // to look like regular OS windows.
    //
    // Fix: every Window that's WindowStyle=None gets a WndProc hook
    // installed at Loaded time. The hook listens for WM_GETMINMAXINFO,
    // reads the current monitor's work area, and overrides MaxPosition
    // / MaxSize / MaxTrackSize to that. Windows then maximises to the
    // visible area only and the taskbar stays put.
    //
    // The hook needs the HWND, which doesn't exist until SourceInitialized;
    // we use Loaded (one routed-event tick later) because there's no
    // routed-event class handler for SourceInitialized. The maximise
    // override applies to the FIRST size change after the user clicks
    // maximise, so a one-tick delay is invisible.
    //
    // Why Loaded and not Initialized: WPF has no routed-event class
    // handler for FrameworkElement.Initialized (it's a normal .NET
    // event, not a routed event, so EventManager.RegisterClassHandler
    // can't bind to it). Loaded fires after the first layout pass; the
    // re-layout / re-render triggered by setting these properties at
    // that point completes in microseconds and is invisible to the user.
    // Explicit XAML settings on individual Windows still work — they
    // just set the same value as the class handler, no conflict.
    //
    // (The original theme picker that previously lived here is gone —
    // the launcher is dark-only "dorado imperial" via Styles/Colors.xaml.)
    protected override void OnStartup(StartupEventArgs e)
    {
        // The elevated helper: this launch exists only to create one mod's registry key
        // (PrivateKeyHelper) for the launcher that started it, then exit with a code. FIRST, before
        // anything below runs: it must not take the single-instance mutex (it would forward "show"
        // to the running launcher and exit having done nothing), must not touch the shared debug
        // log or rotate it, must not repair My Games junctions, and must not create a data folder
        // or open a window — it may be running as another Windows account entirely.
        if (Services.PrivateKeyHelper.IsInvocation(e.Args))
        {
            Services.DiagnosticLog.DisableForHelperProcess();
            var helperExitCode = Services.PrivateKeyHelper.Run(e.Args);
            Environment.ExitCode = helperExitCode;   // the generated Main ignores Run()'s result
            Shutdown(helperExitCode);
            return;
        }
        // The same, for the LAN helper's copy into a game folder this account cannot write.
        if (Services.Multiplayer.LanHelperElevated.IsInvocation(e.Args))
        {
            Services.DiagnosticLog.DisableForHelperProcess();
            var helperExitCode = Services.Multiplayer.LanHelperElevated.Run(e.Args);
            Environment.ExitCode = helperExitCode;
            Shutdown(helperExitCode);
            return;
        }

        base.OnStartup(e);

        // Create the per-user data dir + migrate a pre-existing next-to-exe config
        // BEFORE anything reads config or writes the debug log (MainWindow's ctor).
        Services.AppPaths.EnsureReady();

        // (The log is rotated further down, once this launch is known to be the primary
        // instance. See the comment there.)

        // Global crash net. Before this existed, an unhandled exception killed the
        // process with ZERO in-app trace: no global handler wrote anything, the
        // debug log is truncated each launch, and there was no persistent crash
        // file — so a user-reported crash left nothing to diagnose. Now every
        // unhandled exception is persisted to a crash-<ts>.log that survives the
        // next launch (see DiagnosticLog.WriteCrash), and UI-thread throws are
        // swallowed so the launcher stays usable instead of dying.
        DispatcherUnhandledException += (_, args) =>
        {
            Services.DiagnosticLog.WriteCrash("DispatcherUnhandledException", args.Exception);
            // Log-and-survive: most UI-thread exceptions leave the app usable, and
            // staying up beats a hard crash for a consumer launcher.
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Services.DiagnosticLog.WriteCrash(
                "AppDomain.UnhandledException" + (args.IsTerminating ? " (terminating)" : ""),
                args.ExceptionObject as Exception);

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Services.DiagnosticLog.WriteCrash("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnAnyWindowLoaded));
        // A context menu opened from the keyboard opens under its element, not centred on it.
        Controls.KeyboardContextMenu.Register();

        // (The wol-launcher:// scheme registration lives in MainWindow's ctor,
        // gated on the EnableJoinLinks config flag — App.OnStartup has no config
        // yet. The single-instance mutex/pipe below do NOT depend on it.)

        // Single-instance guard + deep-link handoff. A deep link fired while the
        // launcher is already open must route into the RUNNING instance (join that
        // room), not spawn a second window. Extract any join id from our args, then
        // claim the app-wide mutex.
        var joinId = Services.DeepLinkService.FindJoinLobbyId(Environment.GetCommandLineArgs());
        // The other link a web page can fire: "follow this translator's source". Validated here,
        // confirmed by the player in MainWindow — never acted on directly.
        var addSource = joinId == null
            ? Services.DeepLinkService.FindAddSource(Environment.GetCommandLineArgs())
            : null;
        bool fromInstall = Array.Exists(e.Args, a =>
            string.Equals(a, Services.SelfInstallService.FromInstallArg, StringComparison.OrdinalIgnoreCase));
        // Detected once here so BOTH the primary path (StartMinimized) and the
        // second-instance branch below can read it: a manual double-click (no
        // --minimized) that lands on an already-running tray instance should
        // SHOW the window, but a duplicate auto-start (--minimized) should not.
        bool minimized = Array.Exists(e.Args, a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        // The launcher just replaced itself and this is the replacement. Same handoff problem
        // --from-install solves, and until now nobody had noticed it applies here too: see the
        // wait below.
        bool fromUpdate = Array.Exists(e.Args, a =>
            string.Equals(a, Services.LauncherUpdateService.FromUpdateArg, StringComparison.OrdinalIgnoreCase));
        FromUpdate = fromUpdate;
        // An elevated relaunch that exists to apply a MOD update. It carries one job and the
        // argument IS the job, so the startup auto-update must not restart out from under it.
        // Any form: with an install context attached (--update-now=fresh|copy) an exact match
        // would miss it, and the startup self-update would restart out from under the job.
        bool updateNow = Services.UpdateNowArg.IsPresent(e.Args);
        bool primary;
        try { _instanceMutex = new Mutex(initiallyOwned: true, MutexName, out primary); }
        catch (Exception ex)
        {
            // Fail OPEN: if the mutex can't be created (rare policy/ACL issue), run
            // as a normal instance rather than refusing to start.
            Services.DiagnosticLog.Write($"SingleInstance: mutex failed, running normally: {ex.Message}");
            _instanceMutex = null;
            primary = true;
        }

        // Self-install relaunch: the portable parent starts us with --from-install
        // and is exiting to release the mutex. Wait briefly for that handoff instead
        // of treating this as a duplicate launch and quitting (which would abort the
        // install relaunch). When the parent exits it abandons the mutex →
        // AbandonedMutexException, which we treat as a clean acquisition.
        // fromUpdate joins fromInstall here, and it closes a race that has always been in the
        // manual self-update: RelaunchUpdated starts the child and only THEN does the caller
        // shut down, so the child routinely finds this mutex still held, forwards a "show
        // yourself" to a parent that is dying, and exits - leaving no launcher at all. It
        // survived on timing alone (a 165 MB single-file exe bootstraps slower than a
        // Shutdown()), which is not a guarantee on a cold disk or under an antivirus.
        if (!primary && (fromInstall || fromUpdate) && _instanceMutex != null)
        {
            try { primary = _instanceMutex.WaitOne(TimeSpan.FromSeconds(5)); }
            catch (AbandonedMutexException) { primary = true; }
            catch (Exception ex) { Services.DiagnosticLog.Write($"SingleInstance: from-install wait failed: {ex.Message}"); }
        }

        if (!primary)
        {
            // Another instance owns the app — hand off our intent and exit WITHOUT
            // creating a second MainWindow. A deep link routes into the running
            // instance (join that room); a plain manual relaunch (double-click the
            // .exe while it sits in the tray) asks the running instance to SHOW its
            // window — the Steam/Discord behaviour the user expects. A duplicate
            // auto-start (--minimized) does neither: it wanted the tray.
            if (joinId != null) ForwardJoinToRunningInstance(joinId);
            else if (addSource != null) ForwardAddSourceToRunningInstance(addSource);
            else if (!minimized) ForwardShowToRunningInstance();
            else Services.DiagnosticLog.Write($"SingleInstance: duplicate --minimized launch; staying in tray {ThisCopy()}.");
            Shutdown();
            return;
        }

        // Rotate the log HERE: after the single-instance decision, and before everything else.
        //
        // Before everything else because, when this lived in MainWindow's constructor, the
        // redirect self-heal, the text scale and a whole unattended self-update were written
        // into the PREVIOUS session's file and rotated away a moment later, so none of it could
        // appear in a bundle about the launch it belonged to.
        //
        // After the decision because a SECOND launch rotated the RUNNING launcher's log: the
        // duplicate reset the file, forwarded its "show yourself" and exited, and the launcher
        // that was actually running carried on writing into a fresh file. Measured in a player's
        // bundle: a 69-line session cut off mid-start, and the lag he was reporting split across
        // fragments. Whoever double-clicks the .exe because the launcher "will not open" — the
        // very person a bundle is for — was destroying their own evidence. A duplicate now
        // APPENDS its one line to the running launcher's log instead.
        Services.DiagnosticLog.Reset();
        if (Services.HarnessMode.Active)
            Services.DiagnosticLog.Write($"HARNESS active: data in {Services.AppPaths.DataDir}");
        if (_instanceMutex == null)
            Services.DiagnosticLog.Write("SingleInstance: no mutex (see the previous log); running without the single-instance guard.");

        // Watch the UI thread from the very start, so the window's construction and first render
        // are inside the measurement — that is where an unresponsive launch is reported, and
        // nothing here recorded it before. Silent unless the dispatcher actually stalls.
        Services.DiagnosticLog.StartUiStallWatch(Dispatcher);

        // Developer switch: draw in software, which is how a weak machine is reproduced on a fast
        // one — the frames get expensive and EffectsGovernor should turn the lights off within
        // seconds. Never set on a player's machine; it costs the launcher its GPU.
        if (Environment.GetEnvironmentVariable("AOE3ML_SOFTWARE_RENDER") == "1")
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Services.DiagnosticLog.Write("Rendering: forced to software by AOE3ML_SOFTWARE_RENDER (developer switch).");
        }

        // When this PC is measured to draw too slowly, every moving light goes off for the
        // session (EffectsGovernor). Set before the watch starts: the rendering tier alone can
        // decide it, and that is read the moment the watch starts.
        Services.DiagnosticLog.ReduceEffects = () => Controls.RankBadge.SetReducedEffects(true);

        // ...and count what the stall watch cannot see: layout passes and redraws that are each
        // too quick to register as a stall but never stop coming. See LayoutStormDetector.
        Services.DiagnosticLog.StartLayoutStormWatch(Dispatcher);

        // The testbed's layout probe: answers a request file with the text a player could not read
        // in full. Harness only — a player's launcher starts no timer for it.
        Services.LayoutAudit.StartIfHarness(Dispatcher);
        Services.HarnessHandsOff.StartIfAsked();
        Services.BindingWatch.StartIfHarness();
        Services.ScreenTrace.TimeWindowsIfHarness();

        // Rank badges animate only while the launcher is the foreground application. Behind
        // another program — the game, above all — their light would still cost a frame per
        // frame, measured at up to half a CPU core on the Rooms page.
        Activated += (_, _) => Controls.RankBadge.SetAppActive(true);
        Deactivated += (_, _) => Controls.RankBadge.SetAppActive(false);

        // The two self-heals run only in the PRIMARY instance, which is also new: a duplicate
        // launch used to run them too, and while the running launcher has a redirect mod's game
        // open, "restoring" the redirect would pull the folder out from under that game.
        //
        // Self-heal the My Games redirect: if a previous session left the standard
        // AoE3 save folder junctioned to a redirect-mod's folder (e.g. the launcher
        // was killed while King's Return was up), restore the real vanilla folder.
        // A redirect-mod re-applies its junction when it next launches. Best-effort.
        if (!Services.HarnessMode.Active)
            try { Services.AoE3UserDataRedirect.EnsureDefault(); } catch { /* never block startup */ }

        // Self-heal the setuppath redirect: if a previous session was killed while a
        // stock-exe replacement mod (e.g. Struggle of Indonesia) was up, the real
        // bin\ folder may still be junctioned to the mod's folder — restore it so the
        // base game / other mods load vanilla content. Best-effort.
        if (!Services.HarnessMode.Active)
            try { Services.AoE3SetupPathRedirect.EnsureDefault(); } catch { /* never block startup */ }

        // Primary instance: stash a cold-start deep link for MainWindow to pick up
        // once its UI/session are ready, and start listening for links forwarded by
        // later launches.
        PendingJoinLobbyId = joinId;
        PendingAddSource = addSource;
        StartDeepLinkPipeServer();

        // The auto-start-to-tray flag (detected above). The Run-key registration
        // (see StartupRegistrationService) appends --minimized so a Windows-login
        // launch opens straight to the tray; a manual double-click carries no arg
        // and shows the window normally. MainWindow's Loaded handler reads this and
        // hides to the tray before it paints.
        StartMinimized = minimized;

        // Developer aid: show sample notification cards once the window is up. It exists
        // because a real room invite needs a second player on a second machine, which
        // makes "how does it look" nearly untestable — and because reaching the same
        // preview through Settings takes clicks, which a screenshot script cannot make.
        // "--preview-toasts=N" picks a set of design 142's notices (1-8); bare, the review set.
        var previewToasts = Array.Find(e.Args, a =>
            a.StartsWith("--preview-toasts", StringComparison.OrdinalIgnoreCase));
        PreviewToasts = previewToasts != null;
        if (previewToasts != null && previewToasts.Length > "--preview-toasts=".Length
            && int.TryParse(previewToasts["--preview-toasts=".Length..], out var toastSet))
            PreviewToastsSet = toastSet;

        // Same reasoning one line up, for a window that is three clicks deep. The brand
        // menu is a StaysOpen=false Popup, which closes the instant an automation client
        // invokes the button instead of really clicking it, so a screenshot script cannot
        // reach Settings at all without this.
        OpenSettings = Array.Exists(e.Args, a =>
            a.StartsWith("--open-settings", StringComparison.OrdinalIgnoreCase));
        foreach (var a in e.Args)
        {
            if (a.StartsWith("--open-settings=", StringComparison.OrdinalIgnoreCase))
                OpenSettingsSection = a["--open-settings=".Length..];
            else if (a.StartsWith("--open-tab=", StringComparison.OrdinalIgnoreCase))
                OpenTab = a["--open-tab=".Length..];
            else if (a.StartsWith("--preview-library=", StringComparison.OrdinalIgnoreCase) && Services.HarnessMode.Active)
                PreviewLibrary = a["--preview-library=".Length..];
            else if (a.StartsWith("--preview-dialog=", StringComparison.OrdinalIgnoreCase) && Services.HarnessMode.Active)
                PreviewDialog = a["--preview-dialog=".Length..];
        }

        // The per-mod window, same reason.
        OpenModSettings = Array.Exists(e.Args, a =>
            a.StartsWith("--open-mod-settings", StringComparison.OrdinalIgnoreCase));
        foreach (var a in e.Args)
        {
            if (!a.StartsWith("--open-mod-settings=", StringComparison.OrdinalIgnoreCase)) continue;
            OpenModSettingsTab = a["--open-mod-settings=".Length..];
        }

        // The uninstall and antivirus windows, with made-up data: each is only reachable
        // after committing to delete a mod or after an antivirus has actually eaten a file,
        // which is no way to look at a layout. Both only PAINT - the uninstall preview never
        // runs the plan it shows and the antivirus preview writes no setting.
        foreach (var a in e.Args)
        {
            if (a.StartsWith("--preview-uninstall", StringComparison.OrdinalIgnoreCase))
            {
                int eq = a.IndexOf('=');
                PreviewUninstall = eq > 0 ? a[(eq + 1)..] : "valid";
            }
            if (a.StartsWith("--preview-antivirus", StringComparison.OrdinalIgnoreCase))
            {
                int eq = a.IndexOf('=');
                PreviewAntivirus = eq > 0 ? a[(eq + 1)..] : "notice";
            }
        }

        // A populated tournament bracket, for the same reason as --preview-toasts three
        // lines up and more so: a bracket with sixteen entrants and three played rounds
        // needs sixteen people and fifteen games before anybody can see one.
        DemoTournaments = Array.Exists(e.Args, a =>
            a.StartsWith("--demo-tournaments", StringComparison.OrdinalIgnoreCase));

        // Which of the samples to open on. There are six, one per state worth looking at,
        // and reaching the other five used to mean clicking a row - which is exactly what
        // this argument exists to avoid: a screenshot that needs a click is a screenshot
        // that cannot be scripted, and that was the whole reason for the flag.
        foreach (var a in e.Args)
        {
            if (!a.StartsWith("--demo-tournaments=", StringComparison.OrdinalIgnoreCase)) continue;
            DemoTournamentScenario = a["--demo-tournaments=".Length..];
        }

        // The filled Statistics page, for a sharper version of the same problem: the
        // civilization table needs hundreds of rated matches CARRYING a civilization, and this
        // community has none - the launcher only started recording them. No amount of playing
        // would show that page today.
        foreach (var a in e.Args)
        {
            if (!a.StartsWith("--demo-stats", StringComparison.OrdinalIgnoreCase)) continue;
            DemoStats = true;
            int eq = a.IndexOf('=');
            if (eq > 0) DemoStatsScenario = a[(eq + 1)..];
        }

        // A populated room, for the hardest of these to see by playing: a roster needs other
        // people in it, so the one thing the players panel is FOR cannot be looked at until
        // somebody else has already joined.
        foreach (var a in e.Args)
        {
            // Exactly --demo-room or --demo-room=…: a bare StartsWith would also take --demo-rooms.
            if (!a.Equals("--demo-room", StringComparison.OrdinalIgnoreCase)
                && !a.StartsWith("--demo-room=", StringComparison.OrdinalIgnoreCase)) continue;
            DemoRoom = true;
            int eq = a.IndexOf('=');
            if (eq > 0) DemoRoomScenario = a[(eq + 1)..];
        }

        // The rooms LIST (design 86): seven rooms of every kind need seven hosts.
        foreach (var a in e.Args)
        {
            if (!a.Equals("--demo-rooms", StringComparison.OrdinalIgnoreCase)
                && !a.StartsWith("--demo-rooms=", StringComparison.OrdinalIgnoreCase)) continue;
            DemoRooms = true;
            int eq = a.IndexOf('=');
            if (eq > 0) DemoRoomsScenario = a[(eq + 1)..];
        }

        // The rating screens (design handoff 55): placement, streaks, team rooms, anti-farm and
        // refunds each need dozens of rated matches before a real server can show them.
        foreach (var a in e.Args)
        {
            if (!a.StartsWith("--demo-elo", StringComparison.OrdinalIgnoreCase)) continue;
            DemoElo = true;
            int eq = a.IndexOf('=');
            if (eq > 0) DemoEloScenario = a[(eq + 1)..];
        }

        // Multiplayer closes whenever a newer release exists, and a locally published build
        // is "older" than every released letter build for as long as it lives. This is the
        // maintainer's way in; see Services/LauncherUpdateGate.
        _noUpdateGateArg = Array.Exists(e.Args, a =>
            string.Equals(a, Services.LauncherUpdateGate.BypassArgument, StringComparison.OrdinalIgnoreCase));

        // Diagnostic escape hatch: start the game the way a double-click does, with no
        // re-parenting under explorer. Exists because re-parenting is the ONE thing the
        // launcher does that a double-click cannot, so when a mod starts by hand and dies
        // from the launcher there is otherwise no way to separate the two. Costs the
        // detached launch's only benefit — the game no longer survives force-closing the
        // launcher — which is why it is a switch and not a setting.
        _noReparentArg = Array.Exists(e.Args, a =>
            string.Equals(a, NoReparentArgument, StringComparison.OrdinalIgnoreCase));
        if (_noReparentArg)
            Services.DiagnosticLog.Write(
                $"{NoReparentArgument}: launching the game directly, without re-parenting.");
        if (NoUpdateGate)
        {
            // WHY, not just "it is off": a report of "the gate never appears" has to explain
            // itself from the log, and there are four reasons it might not. The line's ABSENCE
            // is the oracle that matters - it says every way out was false - so keep writing it.
            var why = _noUpdateGateArg ? Services.LauncherUpdateGate.BypassArgument
                    : DebugBuild ? "a debug build"
                    : System.Diagnostics.Debugger.IsAttached ? "a debugger"
                    : "a developer build";
            Services.DiagnosticLog.Write(
                $"Multiplayer will not close for a pending update: {why}.");
        }

        // Text size, applied BEFORE the first window is built so nothing paints at one
        // size and then jumps. It multiplies the font-size tokens and nothing else — see
        // Services/TextScale.cs for why that is not UiScale, and for why the XAML had to
        // move to DynamicResource before it could reach anything.
        ApplyTextScale();
        ApplyGlassLevel();

        // The auto-update's progress window would otherwise BECOME Application.MainWindow -
        // WPF assigns that in the Window CONSTRUCTOR, not at Show() - and under
        // OnMainWindowClose closing it would shut the whole launcher down mid-download, at
        // startup, silently. ShowMainWindow puts the mode back, and is the only place that may.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Held in a field rather than discarded: a discarded task whose exception nobody reads
        // becomes an UnobservedTaskException, and by the time that handler logs it this process
        // would have no window and no way to ever get one.
        _startup = StartAsync(new Services.StartupUpdateGate.Context(
            Headless: StartMinimized,
            ExplicitTask: updateNow || Services.Repair.RepairResume.IsPresent(e.Args) || fromInstall || fromUpdate,
            Bypassed: NoUpdateGate,
            JoinLobbyId: joinId,
            AddSource: addSource));
    }

    private Task? _startup;

    /// <summary>
    /// Everything between the argument parsing and the first window. Asynchronous because the
    /// self-update gate is, and because a blocked dispatcher cannot paint the progress window
    /// it would be blocking for.
    ///
    /// <para><b>It ends in a window or in a Shutdown, on every path.</b> There is no third
    /// outcome: a launch that neither shows anything nor exits is a process the user can only
    /// end from Task Manager - and DispatcherUnhandledException's <c>Handled = true</c>, which
    /// is what keeps ordinary UI throws survivable, is exactly what would produce one here.</para>
    /// </summary>
    private async Task StartAsync(Services.StartupUpdateGate.Context ctx)
    {
        try
        {
            // Delete the previous swap's leftovers before we consider making new ones.
            // MainWindow calls this again a second later on purpose: right after a restart the
            // .old file can still be locked by the parent that is exiting, this call swallows
            // that, and MainWindow's is the retry that actually gets it.
            Services.LauncherUpdateService.CleanupOldVersion();

            var outcome = await Services.StartupUpdateGate.RunAsync(ctx);
            StartupUpdateCheck = outcome.Check;

            if (outcome.Relaunched)
            {
                // The replacement is starting and will wait on our mutex (--from-update). No
                // MainWindow exists, so there is no close-to-tray interception to bypass and
                // no HardExitRequested to set - the same reason the second-instance branch
                // above can simply Shutdown().
                Shutdown();
                return;
            }
        }
        catch (Exception ex)
        {
            // An update must never be the reason somebody cannot open the launcher.
            Services.DiagnosticLog.Write($"Startup auto-update: {ex}");
        }

        try
        {
            ShowMainWindow();
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.WriteCrash("Startup could not build MainWindow", ex);
            Shutdown();   // no window will ever appear; don't leave a headless process behind
        }
    }

    private void ShowMainWindow()
    {
        // StartupUri was removed from App.xaml so the single-instance guard can suppress a
        // second window; create + show the main window ourselves for the primary instance.
        var main = new WarsOfLibertyLauncher.MainWindow();
        MainWindow = main;

        // Back to the mode App.xaml declares, and only once the real main window owns the
        // pointer: leaving OnExplicitShutdown in place would make closing the launcher a no-op.
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        // Even when starting into the tray we call Show() so the window's visual tree
        // (and the Hardcodet TaskbarIcon it hosts) initialises and Loaded fires;
        // the tray hide then happens HERE, the instant Show() returns.
        //
        // THAT ORDER IS LOAD-BEARING AND IT USED TO BE WRONG. MainWindow hid itself from
        // Loaded, which runs INSIDE Show() — before Show's own native ShowWindow — so the
        // hide ran a nested show-helper and the outer Show() then fired a stale ShowWindow
        // at a window WPF believed was hidden. TrayStartParking read that as a show nobody
        // asked for (its log named this very method) and answered with SW_HIDE, leaving WPF
        // saying visible while the HWND had no WS_VISIBLE. From there Show() early-returns
        // for ever and the tray icon can never open the launcher again. See
        // MainWindow.HideToTrayAtStartup.
        //
        // It is PARKED OFF-SCREEN rather than minimized, and that is not a detail: a
        // window that is minimized when Loaded fires has no frame to speak of - the log
        // records it as "window 0x0 DIP" - and everything that runs from Loaded runs
        // against it, including the WindowChrome that draws this launcher's whole title
        // bar. The window then comes back BLACK the first time anything shows it. Parked
        // at its real size it composes once, properly, and nothing flashes because no
        // monitor contains the parking spot. See Services/TrayStartParking.
        if (StartMinimized) Services.TrayStartParking.Park(main);

        // The scope states what Visibility can no longer be trusted to imply: this show is
        // WPF's own. Without it the guard has to infer it, and the inference is wrong for
        // exactly the launch this branch exists for.
        Services.DiagnosticLog.Milestone("MainWindow constructor finished, showing it");
        // Timed: a v1.0.15b bundle shows a single 148-SECOND dispatcher operation right after
        // "window shown", and the whole first layout runs inside this call — the one place a
        // non-converging layout at startup would sit, with nothing else naming it.
        Services.DiagnosticLog.Time("startup: MainWindow.Show", () =>
        {
            // A test launch must not take the keyboard from whoever is working on this PC — except
            // a maximized one: WPF refuses to show a Maximized window that is not activated, and the
            // throw ended every maximized test launch before its first frame.
            if (Services.HarnessMode.Active && main.WindowState != WindowState.Maximized) main.ShowActivated = false;
            using (Services.TrayStartParking.EnterWpfShow(main)) main.Show();
        });
        // The lights run only while the launcher is in front, and that is learned from
        // Activated/Deactivated. A window shown WITHOUT the foreground (the player clicked into
        // another program while it loaded, or a test launch) raises neither, so the flag kept
        // its optimistic start and the update pill pulsed for nobody, ~84 redraws a second.
        // An Activated that arrives a moment later still sets it back.
        Controls.RankBadge.SetAppActive(main.IsActive);

        if (StartMinimized)
        {
            try
            {
                Services.DiagnosticLog.Time("startup: HideToTrayAtStartup", main.HideToTrayAtStartup);
            }
            catch (Exception ex)
            {
                // Never leave it on screen: it is parked off every monitor either way, but a
                // launcher that was asked to start in the tray must not end up shown.
                Services.DiagnosticLog.Write($"Tray start: hide failed — {ex.Message}");
                try { main.Hide(); } catch { /* best-effort */ }
            }
        }
    }

    /// <summary>
    /// The launcher-wide text size, resolved and applied. Best-effort throughout: a font
    /// size is not worth failing a launch over.
    ///
    /// <para>The setting is read straight out of the config JSON rather than through
    /// <c>LauncherConfig.Load()</c>, deliberately. Load runs four migrations and can write
    /// the file, and MainWindow's constructor is about to call it properly a moment later —
    /// doing all of that twice, once for one string, is how a startup path acquires a
    /// second opinion about the config.</para>
    /// </summary>
    /// <summary>Read from the raw JSON for the reason <see cref="ApplyTextScale"/> gives: nothing
    /// may run the config's migrations this early. A missing or bad value is the default.</summary>
    private static void ApplyGlassLevel()
    {
        string? level = null;
        string? effects = null;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Services.AppPaths.ConfigFile));
            if (document.RootElement.TryGetProperty("glassLevel", out var value)
                && value.ValueKind == System.Text.Json.JsonValueKind.String)
                level = value.GetString();
            if (document.RootElement.TryGetProperty("effectsMode", out var mode)
                && mode.ValueKind == System.Text.Json.JsonValueKind.String)
                effects = mode.GetString();
        }
        catch (Exception)
        {
            // No config yet, or an unreadable one: the default level.
        }
        Services.GlassTheme.Apply(level, Services.GlassTheme.IsReduced(effects));
    }

    private static void ApplyTextScale()
    {
        try
        {
            var setting = ReadTextScaleSetting();
            var screen = Services.TextScale.DescribePrimaryScreen();
            TextScaleDiagonalInches = Services.TextScale.DetectPrimaryDiagonalInches();
            TextScaleFactor = Services.TextScale.Resolve(
                setting, TextScaleDiagonalInches, screen.Width, screen.Height, screen.DpiScale);

            Services.TextScale.Apply(TextScaleFactor);
            _textScaleSetting = setting;
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"App.ApplyTextScale: {ex.Message}");
        }
    }

    private static string ReadTextScaleSetting()
    {
        try
        {
            var path = Services.AppPaths.ConfigFile;
            // BOTH keys, resolved by LauncherConfig's own rule rather than by a simpler copy of
            // it. This method reads the raw JSON because it runs before MainWindow and must not
            // fire four migrations for one string, and that shortcut has already cost two bugs:
            // first a fallback literal that drifted from the property's default, then a stored
            // value being obeyed even though nobody had chosen it — which is what pinned every
            // machine that ran one intermediate build to the size that build defaulted to.
            if (!System.IO.File.Exists(path)) return Models.LauncherConfig.DefaultTextScale;
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path));

            var stored = doc.RootElement.TryGetProperty("textScale", out var v)
                         && v.ValueKind == System.Text.Json.JsonValueKind.String
                ? v.GetString()
                : null;
            var chosen = doc.RootElement.TryGetProperty("textScaleExplicitlyChosen", out var c)
                         && c.ValueKind == System.Text.Json.JsonValueKind.True;

            return Models.LauncherConfig.ResolveTextScale(stored, chosen);
        }
        catch
        {
            return Models.LauncherConfig.DefaultTextScale;
        }
    }

    private static string _textScaleSetting = Models.LauncherConfig.DefaultTextScale;

    /// <summary>
    /// One line describing how the text size was arrived at, for the diagnostic log.
    ///
    /// <para>MainWindow writes it, not this class: the resolution happens in
    /// <see cref="OnStartup"/>, which runs BEFORE MainWindow's constructor rotates the log,
    /// so a line written here goes into the PREVIOUS session's file and is missing from the
    /// one a bundle is about.</para>
    /// </summary>
    public static string DescribeTextScale()
    {
        var screen = Services.TextScale.DescribePrimaryScreen();
        return $"Text scale: setting='{_textScaleSetting}' "
             + $"screen={screen.Width}x{screen.Height} dpi={screen.DpiScale:0.00} diagonal="
             + (TextScaleDiagonalInches is double inches ? $"{inches:0.0}\"" : "unknown")
             + $" -> {TextScaleFactor:0.00}";
    }

    /// <summary>The factor currently applied to every font-size token.</summary>
    public static double TextScaleFactor { get; private set; } = 1.0;

    /// <summary>
    /// The primary monitor's physical diagonal, or null when the panel didn't say.
    /// Kept so Settings can show what "Automatic" worked out from without probing again.
    /// </summary>
    public static double? TextScaleDiagonalInches { get; private set; }

    /// <summary>
    /// Re-resolve and re-apply the text size after Settings changed it. Every font size in
    /// the app is a <c>DynamicResource</c>, so this re-lays out the live windows — the
    /// setting needs no restart.
    /// </summary>
    public static void RefreshTextScale(string? setting)
    {
        var screen = Services.TextScale.DescribePrimaryScreen();
        TextScaleFactor = Services.TextScale.Resolve(
            setting, TextScaleDiagonalInches, screen.Width, screen.Height, screen.DpiScale);
        _textScaleSetting = setting ?? Services.TextScale.Auto;
        Services.TextScale.Apply(TextScaleFactor);
        // The Library's four type sizes come from its own clamp()s, not from tokens. Only from the
        // application's thread: Application.MainWindow refuses any other (a test's STA thread).
        if (Current is { } app && app.Dispatcher.CheckAccess())
        {
            var main = app.MainWindow as WarsOfLibertyLauncher.MainWindow;
            main?.ApplyLibraryLayout();
            main?.MultiplayerView?.ApplyChatWidth();
        }
    }

    /// <summary>True when this launch was an auto-start (Windows login) that
    /// should open straight to the system tray — set from the <c>--minimized</c>
    /// argument the Run-key registration appends. MainWindow drains it on Loaded.
    /// </summary>
    public static bool StartMinimized { get; private set; }

    /// <summary>
    /// True when this process IS the replacement a startup auto-update just restarted into.
    /// MainWindow reads it to say so once, because a launcher that closed and reopened on its
    /// own reads as a crash unless something explains it.
    /// </summary>
    public static bool FromUpdate { get; private set; }

    /// <summary>
    /// The self-update check the startup gate already made this launch, or null when it made
    /// none (checks off, the maintainer's bypass, an explicit task) — or when the check got NO
    /// answer (offline, no reply within the gate's timeout, an HTTP error). A failed check is
    /// never handed over (<see cref="Services.StartupUpdateGate.HandOver"/>): shaped like
    /// "nothing newer", it made MainWindow clear the pill and open multiplayer for the session,
    /// so MainWindow asks again itself instead.
    ///
    /// <para>MainWindow CONSUMES it instead of asking GitHub the same question two seconds
    /// later: the unauthenticated API allows 60 requests an hour per IP, which is the whole
    /// reason the ETag machinery exists, and spending two of them on one question would undo
    /// it. Taken once - a later forced check must be a real request.</para>
    /// </summary>
    private static Services.LauncherUpdateService.UpdateCheckResult? StartupUpdateCheck;

    /// <inheritdoc cref="StartupUpdateCheck"/>
    public static Services.LauncherUpdateService.UpdateCheckResult? TakeStartupUpdateCheck()
    {
        var result = StartupUpdateCheck;
        StartupUpdateCheck = null;
        return result;
    }

    /// <summary>True when <c>--preview-toasts</c> was passed: MainWindow fires sample
    /// notification cards from Loaded so their appearance can be inspected (and
    /// screenshotted) without a real invitation arriving. Inert otherwise.</summary>
    public static bool PreviewToasts { get; private set; }

    /// <summary>Which set <c>--preview-toasts=N</c> asked for; 0 when bare.</summary>
    public static int PreviewToastsSet { get; private set; }

    /// <summary><c>--preview-library=updating|installing|stopped</c>, in the test harness only: paints
    /// the Library's download states on the selected mod with nothing being downloaded.</summary>
    public static string? PreviewLibrary { get; private set; }

    /// <summary><c>--preview-dialog=name:variant</c>, in the test harness only: one state of a
    /// dialog that otherwise needs a server, a failure or a long wait to reach.</summary>
    public static string? PreviewDialog { get; private set; }

    /// <summary>True when <c>--open-settings</c> was passed: MainWindow opens the
    /// launcher settings window from Loaded, so the screen can be captured by a script.
    /// Inert otherwise.</summary>
    public static bool OpenSettings { get; private set; }

    /// <summary><c>--open-settings=general|interface|games|mods|advanced</c>.</summary>
    public static string? OpenSettingsSection { get; private set; }

    /// <summary><c>--open-tab=library|workshop|multiplayer</c>: the launcher otherwise opens on
    /// the first tab of the player's saved order, and two tabs have no other route.</summary>
    public static string? OpenTab { get; private set; }

    /// <summary>True when <c>--open-mod-settings</c> was passed. Same screenshot-script
    /// reason as <see cref="OpenSettings"/>.</summary>
    public static bool OpenModSettings { get; private set; }
    /// <summary><c>--open-mod-settings=local-files</c>: which section to open on.</summary>
    public static string? OpenModSettingsTab { get; private set; }

    /// <summary><c>--preview-uninstall=valid|overlay|copy|invalid|base|nothing</c>.</summary>
    public static string? PreviewUninstall { get; private set; }

    /// <summary><c>--preview-antivirus=notice|blocked|notice-one</c>.</summary>
    public static string? PreviewAntivirus { get; private set; }

    /// <summary>True when <c>--demo-tournaments</c> was passed: MainWindow opens the
    /// Multiplayer tab on Tournaments and fills it with fabricated brackets, so their
    /// appearance can be judged without a backend, an account or a played match.
    ///
    /// <para>Like every other argument here it is defeated by the single-instance mutex
    /// when a launcher is already running — which is precisely why the same preview also
    /// has a button in Settings → Developer. Inert otherwise.</para></summary>
    public static bool DemoTournaments { get; private set; }

    /// <summary>Which sample <c>--demo-tournaments=&lt;name&gt;</c> asked for, or null for the
    /// first one. Matched loosely against the scenario names, because this is a developer
    /// argument and refusing a near miss would only cost a second attempt.</summary>
    public static string? DemoTournamentScenario { get; private set; }

    /// <summary>True when <c>--demo-stats</c> was passed: the Statistics subtab opens filled
    /// with fabricated community figures. Same single-instance caveat as every other argument
    /// here, and the same button in Settings for when a launcher is already running.</summary>
    public static bool DemoStats { get; private set; }

    /// <summary><c>full</c> for the table with a sample behind it, <c>empty</c> for the state
    /// this community is actually in. Null means the filled one, because the empty one is what
    /// the real server already shows.</summary>
    public static string? DemoStatsScenario { get; private set; }

    /// <summary>True when <c>--demo-room</c> was passed: the room window opens on a
    /// fabricated room with its buttons inert. Same single-instance caveat as every other
    /// argument here, and the same button in Settings for when a launcher is already
    /// running.</summary>
    public static bool DemoRoom { get; private set; }

    /// <summary>Which sample <c>--demo-room=&lt;name&gt;</c> asked for - <c>1v1</c>,
    /// <c>2v2</c>, <c>full</c> or <c>long-name</c>. Null means the 1v1, which is the room
    /// the redesign is about.</summary>
    public static string? DemoRoomScenario { get; private set; }

    /// <summary>True when <c>--demo-rooms</c> was passed: the Rooms page opens on sample rooms
    /// (design 86). Same single-instance caveat as the others, and a Settings button.</summary>
    public static bool DemoRooms { get; private set; }

    /// <summary><c>86a</c>..<c>86e</c> (or empty / loading / error / offline); null is 86a.</summary>
    public static string? DemoRoomsScenario { get; private set; }

    /// <summary>True when <c>--demo-elo</c> was passed: one scene of the rating preview opens once
    /// the window is up. Same single-instance caveat as every other argument here, and the same
    /// entry in Settings → Developer for when a launcher is already running.</summary>
    public static bool DemoElo { get; private set; }

    /// <summary>Which scene <c>--demo-elo=&lt;scene&gt;</c> asked for — <c>ranking</c>,
    /// <c>placement</c>, <c>profile</c>, <c>room1v1</c>, <c>roomteams</c>, <c>countdown</c>,
    /// <c>result</c>, <c>history</c>, <c>highlights</c> or <c>refund</c>. Null or unknown means
    /// the ranking.</summary>
    public static string? DemoEloScenario { get; private set; }

    /// <summary>Whether <c>--no-update-gate</c> was on the command line.</summary>
    private static bool _noUpdateGateArg;

    /// <summary>The switch, as typed on the command line.</summary>
    public const string NoReparentArgument = "--no-reparent";

    private static bool _noReparentArg;

    /// <summary>
    /// Start the game with a plain shell launch instead of re-parenting it under
    /// explorer.exe — i.e. exactly what double-clicking the executable does.
    ///
    /// <para>A diagnostic switch, not a feature. When a mod starts fine by hand and dies
    /// seconds after starting from the launcher, re-parenting is the only difference left to
    /// test, and there was no way to test it without building a one-off binary. Turning it on
    /// gives up what detaching buys: the game is a child of the launcher again, so force-closing
    /// the launcher takes the game with it.</para>
    ///
    /// <para>Scope: the normal PLAY path (<c>GameLauncher.Launch</c>). The multiplayer
    /// launch-and-watch path still re-parents, because there the watcher is what reports the
    /// match and a plain launch would change more than it isolates.</para>
    /// </summary>
    public static bool NoReparent => _noReparentArg;

    /// <summary>
    /// True when this build was compiled with the DEBUG symbol — the one conditional line in
    /// the launcher, and the only honest way to ask "is a developer running me?".
    /// </summary>
    private const bool DebugBuild =
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>
    /// Multiplayer stays open even while a newer release is pending: the
    /// <c>--no-update-gate</c> switch, a debug build, a debugger attached, or a build running
    /// out of its own output folder. See <see cref="Services.LauncherUpdateGate.Bypassed"/>
    /// for why each one, and why the last had to be added.
    ///
    /// <para>Computed on every read rather than fixed at startup, so attaching a debugger to
    /// a launcher that is already running lifts the cover on the next repaint instead of on
    /// the next launch.</para>
    ///
    /// <para><c>AppContext.BaseDirectory</c>, deliberately, and not
    /// <c>Environment.ProcessPath</c>: started as <c>dotnet Aoe3ModLauncher.dll</c> — which is
    /// how CONTRIBUTING.md's smoke test starts it — the process path is <c>dotnet.exe</c>, in
    /// a folder that has nothing to do with the build. The process path IS what the size
    /// comes from, though: under that smoke test it is the size of <c>dotnet.exe</c>, a stub
    /// like the apphost, so the answer stays "developer" there.</para>
    /// </summary>
    public static bool NoUpdateGate => Services.LauncherUpdateGate.Bypassed(
        _noUpdateGateArg,
        DebugBuild,
        System.Diagnostics.Debugger.IsAttached,
        Services.LauncherUpdateGate.IsDeveloperBuild(AppContext.BaseDirectory, s_processExeLength.Value));

    /// <summary>
    /// The running executable's size on disk, read once: it cannot change under a live
    /// process, and <see cref="NoUpdateGate"/> is evaluated on every repaint. Unreadable — a
    /// null <c>ProcessPath</c>, a file that moved — reads as huge, which is the player side:
    /// a player wrongly read as a developer would stop receiving updates.
    /// </summary>
    // One reader (LauncherUpdateService.RunningImageLength), two deliberate sentinels for
    // "unknown". Here it is long.MaxValue — the PLAYER side, because a player wrongly read as a
    // developer stops being offered updates at all. AutoUpdatePolicy.IsOurExecutable passes 0
    // for the same unknown, because there the question is whether to rename somebody's binary
    // and an unmeasurable image must fall to the safe side. Both call sites say so; this is the
    // pair most likely to look like an inconsistency somebody should "fix".
    private static readonly Lazy<long> s_processExeLength = new(() =>
        Services.LauncherUpdateService.RunningImageLength(Environment.ProcessPath)
            ?? long.MaxValue);

    // ---- Single-instance + deep-link IPC -------------------------------------

    // Local\ = per-session single-instance (a deep link fired from a browser runs
    // in the SAME session, so it reaches this instance). Global\ would wrongly
    // block a second Windows user on a shared PC.
    // The suffix is empty for every launcher a player runs. See Services/HarnessMode.
    private static string MutexName => @"Local\WarsOfLibertyLauncher.SingleInstance.v1" + Services.HarnessMode.InstanceSuffix;
    private static string PipeName => "WarsOfLibertyLauncher.DeepLink.v1" + Services.HarnessMode.InstanceSuffix;
    // Pipe sentinel: "bring the running window to the front" (a plain relaunch,
    // no deep link). The underscores make it an invalid lobby id, so it can never
    // collide with a real join payload in DeepLinkPipeLoop.
    private const string ShowCommand = "__show__";
    private static Mutex? _instanceMutex;

    /// <summary>Cold-start join deep link (set before MainWindow exists); MainWindow
    /// drains it on load. Null when the launch carried no deep link.</summary>
    public static string? PendingJoinLobbyId { get; private set; }

    /// <summary>Raised (on the UI thread) when a join deep link arrives from a later
    /// launch forwarded over the IPC pipe. MainWindow subscribes.</summary>
    public static event Action<string>? JoinRequested;

    /// <summary>Marks the cold-start deep link consumed so a mod-switch re-check
    /// doesn't reprocess it.</summary>
    public static void ClearPendingJoin() => PendingJoinLobbyId = null;

    /// <summary>Pipe prefix for an add-source link. It contains a space, so it can never pass
    /// as a lobby id, and an older running launcher simply logs it as an invalid payload.</summary>
    private const string AddSourcePrefix = "src ";

    /// <summary>Longest line the pipe reads — a link is capped well below this.</summary>
    private const int MaxPipeLine = 4096;

    /// <summary>A validated add-source link that arrived before the window existed.</summary>
    public static Services.TranslationSourceRef? PendingAddSource { get; private set; }

    /// <summary>Raised (on the UI thread) when an add-source link arrives from a later launch.</summary>
    public static event Action<Services.TranslationSourceRef>? AddSourceRequested;

    public static void ClearPendingAddSource() => PendingAddSource = null;

    /// <summary>
    /// One line from the pipe, never longer than <paramref name="max"/> characters: any program
    /// on the machine can connect to it, and an unbounded ReadLine would buffer whatever it sends.
    /// </summary>
    private static string? ReadBoundedLine(StreamReader reader, int max)
    {
        var sb = new StringBuilder();
        int c;
        while ((c = reader.Read()) >= 0)
        {
            if (c == '\n') break;
            if (c == '\r') continue;
            if (sb.Length >= max) return null;
            sb.Append((char)c);
        }
        return sb.Length == 0 && c < 0 ? null : sb.ToString();
    }

    private void StartDeepLinkPipeServer()
    {
        var t = new Thread(DeepLinkPipeLoop) { IsBackground = true, Name = "DeepLinkPipe" };
        t.Start();
    }

    private void DeepLinkPipeLoop()
    {
        while (true)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.None);
                server.WaitForConnection();
                using var reader = new StreamReader(server, Encoding.UTF8);
                var line = ReadBoundedLine(reader, MaxPipeLine)?.Trim();
                if (line == ShowCommand)
                    DispatchShow();
                else if (Services.DeepLinkService.IsValidLobbyId(line))
                    DispatchJoin(line!);
                // Re-validated here: the pipe is as untrusted as the browser that fired the link.
                else if (line != null && line.StartsWith(AddSourcePrefix, StringComparison.Ordinal)
                         && Services.DeepLinkService.TryParseAddSource(line[AddSourcePrefix.Length..], out var source)
                         && source != null)
                    DispatchAddSource(source);
                else
                    Services.DiagnosticLog.Write($"DeepLink pipe: ignored invalid payload.");
            }
            catch (Exception ex)
            {
                Services.DiagnosticLog.Write($"DeepLink pipe error: {ex.Message}");
                try { Thread.Sleep(500); } catch { /* backoff */ }
            }
        }
    }

    private void DispatchJoin(string lobbyId)
    {
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                // BringToForeground() SHOWS a window that was hidden to the tray
                // (a bare Activate() can't un-hide a Hide()'d window) as well as
                // un-minimising + fronting it, so a join link works whether the
                // launcher is in the tray, minimised, or just buried behind others.
                // No window yet - a link clicked during a startup auto-update's download, or
                // in the first moments of a cold start. Stash it where MainWindow's Loaded
                // already drains it from; the old code front-ended a null and invoked an event
                // with no subscribers, i.e. dropped the link without a trace.
                if (MainWindow is not WarsOfLibertyLauncher.MainWindow live)
                {
                    PendingJoinLobbyId = lobbyId;
                    Services.DiagnosticLog.Write(
                        "DeepLink: arrived before the window existed; held for startup.");
                    return;
                }

                live.BringToForeground();
                JoinRequested?.Invoke(lobbyId);
            }
            catch (Exception ex)
            {
                Services.DiagnosticLog.Write($"DeepLink dispatch failed: {ex.Message}");
            }
        });
    }

    private void DispatchAddSource(Services.TranslationSourceRef source)
    {
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                if (MainWindow is not WarsOfLibertyLauncher.MainWindow live)
                {
                    PendingAddSource = source;
                    Services.DiagnosticLog.Write("DeepLink: add-source arrived before the window existed; held for startup.");
                    return;
                }
                live.BringToForeground();
                AddSourceRequested?.Invoke(source);
            }
            catch (Exception ex)
            {
                Services.DiagnosticLog.Write($"DeepLink add-source dispatch failed: {ex.Message}");
            }
        });
    }

    private static void ForwardAddSourceToRunningInstance(Services.TranslationSourceRef source)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client, Encoding.UTF8) { AutoFlush = true };
            // The canonical link rebuilt from the validated source, never the raw argument.
            writer.WriteLine(AddSourcePrefix + Services.DeepLinkService.BuildAddSourceUri(source));
            Services.DiagnosticLog.Write($"DeepLink: forwarded add-source to running instance {ThisCopy()}.");
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"DeepLink: forward add-source failed: {ex.Message}");
        }
    }

    /// <summary>Restore + foreground the running window — a plain relaunch of the
    /// .exe while the launcher sits in the tray.</summary>
    private void DispatchShow()
    {
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                (MainWindow as WarsOfLibertyLauncher.MainWindow)?.BringToForeground();
                Services.DiagnosticLog.Write("SingleInstance: relaunch — brought running window to front.");
            }
            catch (Exception ex)
            {
                Services.DiagnosticLog.Write($"SingleInstance: show dispatch failed: {ex.Message}");
            }
        });
    }

    private static void ForwardJoinToRunningInstance(string lobbyId)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client, Encoding.UTF8) { AutoFlush = true };
            writer.WriteLine(lobbyId);
            Services.DiagnosticLog.Write($"DeepLink: forwarded join '{lobbyId}' to running instance {ThisCopy()}.");
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"DeepLink: forward to running instance failed: {ex.Message}");
        }
    }

    /// <summary>Ask the already-running instance to bring its window to the front
    /// (the user relaunched the .exe while it sat in the tray).</summary>
    /// <summary>
    /// Which copy of the launcher wrote a duplicate-instance line. Those lines land in the RUNNING
    /// launcher's log (a duplicate does not rotate it), and with several loose copies on a disk —
    /// Desktop, Downloads, Downloads (1) — "a duplicate launched" said nothing about which one.
    /// </summary>
    private static string ThisCopy()
        => $"(this copy: '{Environment.ProcessPath}' {Services.LauncherUpdateService.CurrentInformationalTag})";

    private static void ForwardShowToRunningInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client, Encoding.UTF8) { AutoFlush = true };
            writer.WriteLine(ShowCommand);
            Services.DiagnosticLog.Write($"SingleInstance: forwarded show request to running instance {ThisCopy()}.");
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Write($"SingleInstance: forward show failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Apply the HiDPI-crisp rendering settings + the maximize-respects-
    /// taskbar hook to a Window the first time it loads. Idempotent —
    /// re-running on the same Window just re-sets the same values and
    /// the second AddHook is shadowed by HwndSource's internal dedup.
    /// </summary>
    private static void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w) return;

        // Loaded runs before WPF's own ShowWindow, so this still decides how the window appears.
        if (Services.HarnessMode.Active && w.WindowState != WindowState.Maximized) w.ShowActivated = false;

        // -- HiDPI crispness (always on) -- a no-op for a window that already called
        // PrepareBeforeShow, since the values are the same.
        ApplyRenderingDefaults(w);

        // -- Rank badges pause in a minimized window --
        //
        // A minimized window's content still reports itself visible, so nothing inside it ever
        // hears that it went off screen, and an animated badge there kept WPF drawing frames for
        // nobody. Every window, not only the main one: the room window carries badges too.
        w.StateChanged += (_, _) => WarsOfLibertyLauncher.Controls.RankBadge.Reevaluate();

        // -- Maximize-respects-taskbar (only Windows with no OS chrome) --
        //
        // Regular Windows (WindowStyle=SingleBorderWindow or Three­Dim…)
        // already maximise to the work area by default — Windows handles
        // that internally for them. Only chrome-less Windows fall through
        // to "use the full monitor" behaviour, so we restrict the hook
        // to those. Saves a no-op WndProc on every dialog that opts to
        // keep the native title bar.
        if (ShouldApplyLauncherChrome(w.WindowStyle, w.AllowsTransparency))
        {
            ApplyWindowChrome(w);
            InstallMaximizeFix(w);
            InstallRoundedCorners(w);
        }

        // -- Close lingering transient menus when a dialog opens --
        //
        // The launcher's hand-built popups (brand dropdown, dashboard MODS
        // switcher) are AllowsTransparency + StaysOpen=false, whose WPF
        // auto-dismiss is unreliable when a non-modal Window steals activation
        // — so they linger behind a freshly-opened dialog (the "open MODS,
        // click the gear, the menu stays open" bug). Centralise the fix here
        // rather than in every opener: when ANY secondary window appears or is
        // re-activated, close the tracked popup. Loaded fires once per fresh
        // dialog instance (e.g. ModPropertiesDialog is rebuilt each open) and
        // covers the common case; the Activated subscription additionally
        // covers single-instance dialogs reused via Activate() (LauncherSettings
        // / Lobby), where Loaded won't fire again. MainWindow is EXCLUDED so
        // its own activation never closes a popup that legitimately lives on it.
        // Fully-qualified type name: inside App (derives from Application),
        // bare `MainWindow` binds to the inherited Application.MainWindow
        // PROPERTY, not our window type — so qualify to disambiguate. The desktop notices are
        // excluded too: they come up by themselves, and one arriving (or being answered) must not
        // close the menu the player has open.
        if (w is not (WarsOfLibertyLauncher.MainWindow or Controls.DesktopToastWindow))
        {
            Controls.ChromePopups.CloseOpen();
            w.Activated += (_, _) => Controls.ChromePopups.CloseOpen();
        }
    }

    // ==================================================================
    // Global custom-chrome WindowChrome
    // ==================================================================

    /// <summary>
    /// Apply the launcher's standard <see cref="WindowChrome"/> to a
    /// WindowStyle=None window so each window no longer repeats the block.
    /// CaptionHeight matches the window's own TitleBar height so the native
    /// caption region (drag / double-click-maximize / restore-on-drag) always
    /// covers the whole bar: the slim TitleBarHeight token for every secondary
    /// window, and the classic TitleBarHeightMain token for the main launcher
    /// header (which keeps the taller bar). ResizeBorderThickness is 6 for
    /// resizable windows (edge-drag) and 0 otherwise. Windows that already
    /// declared a WindowChrome in XAML are left untouched, so this is a safe
    /// additive default. No-op if the token is missing.
    /// </summary>
    /// <summary>
    /// Whether this window wants the launcher's own chrome.
    ///
    /// <para>No native title bar was the whole test, and it caught one window it should not
    /// have: <c>DesktopToastWindow</c>. That one is <c>WindowStyle.None</c> like the dialogs,
    /// but it is also the only <c>Window</c> in the repository with
    /// <c>AllowsTransparency = true</c> - every dialog sets it to False by hand - and it is
    /// transparent on purpose, because the toast cards carry their own rounded corners and
    /// their own shadow over whatever is behind them.</para>
    ///
    /// <para>Chrome on a layered window is not free decoration: <see cref="ApplyWindowChrome"/>
    /// gives it a 44 px caption region and <see cref="InstallRoundedCorners"/> asks DWM to round
    /// the WINDOW rectangle. Over a transparent toast host that is a bordered rectangle drawn
    /// around and beside the cards, which is how it was reported. The maximize fix is meaningless
    /// there too - nothing maximises a toast.</para>
    ///
    /// <para>So the rule is "no title bar of its own AND it does not draw its own shape". A
    /// window that asked for transparency has said its shape is its business.</para>
    /// </summary>
    internal static bool ShouldApplyLauncherChrome(WindowStyle style, bool allowsTransparency)
        => style == WindowStyle.None && !allowsTransparency;

    /// <summary>
    /// The launcher's rendering defaults: <c>UseLayoutRounding</c> — the single biggest fix for
    /// blurry WPF text at non-100% DPI, rounding every layout coordinate to a whole device pixel —
    /// and the inherited <c>TextOptions</c> trio set on the window root, which cascades to every
    /// piece of text inside it.
    /// </summary>
    internal static void ApplyRenderingDefaults(Window w)
    {
        w.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(w, TextHintingMode.Fixed);
    }

    /// <summary>
    /// Dresses a window BEFORE its first layout: the rendering defaults and the launcher chrome
    /// that <see cref="OnAnyWindowLoaded"/> would otherwise apply at <c>Loaded</c>.
    ///
    /// <para>For a hot-path window. Rounding and the TextOptions are AffectsMeasure and
    /// inherited, so arriving at Loaded they throw the first layout away, and the chrome attaching
    /// then forces another — the room window was measured up to three times inside its own
    /// <c>Show()</c>. The values are the SAME ones Loaded applies, so Loaded is a no-op afterwards.
    /// Call it after <c>InitializeComponent</c> (the chrome reads <c>ResizeMode</c>). The HWND
    /// hooks — maximize fix, rounded corners, the badge state hook — stay at Loaded, where the
    /// HWND exists. Never for MainWindow, whose tray parking depends on when its chrome attaches.</para>
    /// </summary>
    internal static void PrepareBeforeShow(Window w)
    {
        ApplyRenderingDefaults(w);
        if (ShouldApplyLauncherChrome(w.WindowStyle, w.AllowsTransparency)) ApplyWindowChrome(w);
    }

    private static void ApplyWindowChrome(Window w)
    {
        if (WindowChrome.GetWindowChrome(w) != null)
            return;

        // Qualify the type as in OnAnyWindowLoaded: bare MainWindow binds to the
        // inherited Application.MainWindow property, not our window type. MainWindow has
        // TWO bar heights (34 in the compact layout, 36 in the wide one — design handoff
        // turns 38-39), and the key comes from the same helper its own bar reads, so the drag
        // region and the bar can never disagree.
        string heightKey = w is WarsOfLibertyLauncher.MainWindow mw
            ? MainTitleBarHeightKey(mw.IsCompactChrome)
            : "TitleBarHeight";

        double caption = 44;
        if (Current?.TryFindResource(heightKey) is double h)
            caption = h;

        bool resizable = w.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;

        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = caption,
            ResizeBorderThickness = new Thickness(resizable ? 6 : 0),
            CornerRadius = new CornerRadius(0),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false,
        });
    }

    /// <summary>
    /// The resource key holding MainWindow's title-bar height for a layout. THE ONE place that
    /// answer lives: <see cref="ApplyWindowChrome"/> derives the caption region from it and
    /// <c>MainWindow.ApplyCompactHeader</c> sizes the bar from it, because a caption region
    /// taller than the bar drags the window from the top of whatever sits under it, and one
    /// shorter leaves a strip of bar that does not drag — both silent.
    /// </summary>
    internal static string MainTitleBarHeightKey(bool compact)
        => compact ? "TitleBarHeightMainCompact" : "TitleBarHeightMain";

    /// <summary>
    /// Re-points MainWindow's caption region at the bar height of the layout it just switched
    /// to. Called in the SAME call that resizes the bar, so the two never disagree for a frame.
    /// A WindowChrome that has been frozen (it is a Freezable) is replaced with a clone; an
    /// unfrozen one is edited in place — WindowChromeWorker reads CaptionHeight live on every
    /// WM_NCHITTEST.
    /// </summary>
    internal static void SyncMainCaptionHeight(Window w, bool compact)
    {
        var chrome = WindowChrome.GetWindowChrome(w);
        if (chrome == null) return;   // not loaded yet: ApplyWindowChrome reads the layout itself
        if (Current?.TryFindResource(MainTitleBarHeightKey(compact)) is not double h) return;
        if (chrome.CaptionHeight == h) return;

        if (chrome.IsFrozen)
        {
            var copy = (WindowChrome)chrome.Clone();
            copy.CaptionHeight = h;
            WindowChrome.SetWindowChrome(w, copy);
        }
        else
        {
            chrome.CaptionHeight = h;
        }
    }

    // ==================================================================
    // Rounded corners on Windows 11 (DWMWA_WINDOW_CORNER_PREFERENCE)
    // ==================================================================

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    private enum DWM_WINDOW_CORNER_PREFERENCE : uint
    {
        DWMWCP_DEFAULT = 0,
        DWMWCP_DONOTROUND = 1,
        DWMWCP_ROUND = 2,
        DWMWCP_ROUNDSMALL = 3,
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>
    /// Ask DWM to clip this Window to a rounded rectangle on
    /// Windows 11+. No-op on older Windows (the attribute id is
    /// unrecognised there and the call returns an error HRESULT we
    /// deliberately ignore).
    /// </summary>
    private static void InstallRoundedCorners(Window w)
    {
        var helper = new WindowInteropHelper(w);
        if (helper.Handle == IntPtr.Zero) return;
        int pref = (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(helper.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }

    // ==================================================================
    // Maximize-respects-taskbar: WM_GETMINMAXINFO interop
    // ==================================================================

    private const int WM_GETMINMAXINFO = 0x0024;
    private const int MONITOR_DEFAULTTONEAREST = 0x00000002;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    /// <summary>
    /// Wire a WndProc hook on the Window's HWND that responds to
    /// WM_GETMINMAXINFO with the current monitor's WORK area (excluding
    /// the taskbar) instead of letting Windows default to the full
    /// monitor rectangle. The hook lives for the Window's lifetime;
    /// HwndSource cleans it up when the HWND is destroyed.
    /// </summary>
    private static void InstallMaximizeFix(Window w)
    {
        var helper = new WindowInteropHelper(w);
        var source = HwndSource.FromHwnd(helper.Handle);
        if (source == null) return;
        source.AddHook(MaximizeFixWndProc);
    }

    private static IntPtr MaximizeFixWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;

        // Snap the MINMAXINFO struct out of the lParam buffer, edit it,
        // write it back. Marshal.StructureToPtr's third param (fDeleteOld)
        // is false because the unmanaged buffer wasn't allocated by us
        // — Windows owns it and just wants us to mutate in place.
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor != IntPtr.Zero)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var work = info.rcWork;
                var mon = info.rcMonitor;
                // MaxPosition is monitor-relative (origin = top-left of
                // the monitor that owns the window), so subtract the
                // monitor's origin from the work area's origin. On a
                // single-monitor / left-anchored taskbar setup this is
                // (0, 0); with a side-mounted taskbar or a non-primary
                // monitor it shifts.
                mmi.ptMaxPosition.X = Math.Abs(work.Left - mon.Left);
                mmi.ptMaxPosition.Y = Math.Abs(work.Top - mon.Top);
                mmi.ptMaxSize.X = Math.Abs(work.Right - work.Left);
                mmi.ptMaxSize.Y = Math.Abs(work.Bottom - work.Top);
                mmi.ptMaxTrackSize.X = mmi.ptMaxSize.X;
                mmi.ptMaxTrackSize.Y = mmi.ptMaxSize.Y;
            }
        }

        Marshal.StructureToPtr(mmi, lParam, fDeleteOld: false);
        handled = true;
        return IntPtr.Zero;
    }
}
