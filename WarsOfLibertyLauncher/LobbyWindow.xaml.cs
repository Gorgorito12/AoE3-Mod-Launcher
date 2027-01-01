using System.Collections.Generic;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// Non-modal lobby window. Replaces the in-tab Canvas overlay that
/// used to live inside <see cref="Controls.MultiplayerTab"/> (the
/// <c>RoomPanel</c> Grid + Canvas + floating-card Border).
///
/// Lifecycle:
///   • Created and <see cref="Window.Show()"/>n by MultiplayerTab when
///     the session enters a room (joined or created).
///   • Tracked in a single-instance field on MultiplayerTab; re-entering
///     a room with the window already open just <see cref="Window.Activate"/>s
///     it instead of stacking a duplicate.
///   • Closed (X / Esc / Alt+F4 / external Close) fires
///     <see cref="Window.Closed"/>; MultiplayerTab clears its single-instance
///     field and triggers a leave-room flow on the session if the user
///     dismissed mid-lobby.
///
/// Why a real Window: the previous in-tab popup looked modal because
/// of its floating-card chrome and dropshadow even though it was
/// technically non-modal. A real top-level Window gives the user:
///   • OS-native edge-drag resize (instead of a custom Thumb grip)
///   • Drag-to-move outside the launcher's bounds
///   • Alt-tab visibility (or not — controlled by ShowInTaskbar)
///   • Independent minimise from the main launcher window
/// — which is the menu/properties dialog pattern (see the non-modal
/// sheets rule in .claude/rules/ui-layout.md).
///
/// Click forwarding: the lobby UI logic (rendering, chat send, match
/// phase transitions, etc.) lives in MultiplayerTab — it's tightly
/// coupled to <see cref="MultiplayerSession"/> events, the catalog,
/// telemetry, and the rest of the tab's state. Rather than move all
/// that across, this window exposes a set of <c>Action</c> callbacks
/// that MultiplayerTab populates on construction; the XAML click
/// handlers (<see cref="LeaveRoomButton_Click"/> etc.) are tiny
/// forwarders that invoke those callbacks. MultiplayerTab reads/writes
/// the UI elements directly via the field-modifier-internal x:Name
/// fields auto-generated for the Window (same assembly = accessible).
///
/// The window stores its <see cref="MultiplayerSession"/> reference but
/// deliberately does NOT subscribe to its events — that subscription
/// already exists on MultiplayerTab and continues to drive the UI.
/// Storing the session here is just so future callers / event handlers
/// that need it (chat send composing, etc.) can reach it without
/// passing it through every callback.
/// </summary>
public partial class LobbyWindow : Window
{
    /// <summary>
    /// Session this lobby window is rendering. Held so click handlers
    /// that need session data (e.g. "am I the host?") can reach it
    /// without round-tripping through a callback.
    /// </summary>
#pragma warning disable IDE0052 // Field is intentionally held for future direct callers.
    private readonly MultiplayerSession _session;
#pragma warning restore IDE0052

    // ------------------------------------------------------------------
    // Click forwarder callbacks. MultiplayerTab populates these on
    // construction; the XAML click handlers below invoke whichever is
    // non-null. Defaulted nullable so a window opened without callbacks
    // (e.g. designer preview) doesn't NRE on every click.
    // ------------------------------------------------------------------

    /// <summary>"Leave room" button + title-bar close — same flow.</summary>
    public Action? OnLeaveRoom { get; set; }

    /// <summary>"Mark as ready" / "Ready" toggle button.</summary>
    public Action? OnReady { get; set; }

    /// <summary>"Start game" (host only).</summary>
    public Action? OnStart { get; set; }

    /// <summary>"Cancel game" / "Leave game" while a match is running.</summary>
    public Action? OnInGameCancel { get; set; }

    /// <summary>Cancel on a team room's countdown card (design 55i).</summary>
    public Action? OnCountdownCancel { get; set; }

    /// <summary>
    /// "Open the game" — relaunch AoE3 after it closed while the room carried on playing.
    /// Purely local: it sends nothing to the server and does not disturb the other players.
    /// </summary>
    public Action? OnRejoinGame { get; set; }

    /// <summary>Pencil beside the room name — rename the room (host only).</summary>
    public Action? OnRenameRoom { get; set; }

    /// <summary>The host opens the room's settings.</summary>
    public Action? OnRoomSettings { get; set; }

    /// <summary>Escape, once nothing in the window wanted it; true when the room used it.</summary>
    public Func<bool>? OnEscape { get; set; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && OnEscape?.Invoke() == true) e.Handled = true;
    }

    /// <summary>"Stop searching" (design 96): the room is only a search, so nothing is asked.</summary>
    public Action? OnStopQuickMatch { get; set; }

    /// <summary>"Open the assistant" in the search's footer when Radmin is not ready.</summary>
    public Action? OnQuickRadminHelp { get; set; }

    /// <summary>"Clear chat" — wipes the local chat log only.</summary>
    public Action? OnClearChat { get; set; }

    /// <summary>The header's code chip: copies the code and confirms it on the chip.</summary>
    public Action? OnCopyCodeChip { get; set; }

    /// <summary>The footer's second button, which depends on the state (Find another, the
    /// Radmin assistant).</summary>
    public Action? OnFooterSecondary { get; set; }

    /// <summary>"View bracket", in the header of a tournament room.</summary>
    public Action? OnViewBracket { get; set; }

    /// <summary>"Rematch", after a match.</summary>
    public Action? OnRematch { get; set; }

    /// <summary>"See it in your history": the match just played, in the player's own.</summary>
    public Action? OnOpenHistory { get; set; }

    /// <summary>"Don't show again", on the Record Game reminder.</summary>
    public Action? OnMuteRecordReminder { get; set; }

    /// <summary>
    /// "Don't show this again" on the Record Game band. The ONLY way that reminder is ever
    /// silenced — it is never inferred from a match that happened to record, because one
    /// success says nothing about whether the next match's checkbox will be ticked.
    /// </summary>
    /// <summary>Invite someone to this room (the link beside the PLAYERS header).</summary>
    public Action? OnInvitePlayers { get; set; }

    /// <summary>Explain where AoE3 hides the per-match Record Game checkbox.</summary>
    public Action? OnRecordHelp { get; set; }

    /// <summary>The host of a casual room starts without waiting for everyone (asked first).</summary>
    public Action? OnForceStart { get; set; }

    /// <summary>The automatic-entry card's button: set the entry up, or see why it cannot be.</summary>
    public Action? OnLanSetup { get; set; }

    /// <summary>The automatic-entry card's switch, with its new state.</summary>
    public Action<bool>? OnLanSwitch { get; set; }

    /// <summary>Copy the room code (the alone-in-the-room box).</summary>
    public Action? OnCopyRoomCode { get; set; }

    /// <summary>Announce this room in the global chat (the alone-in-the-room box).</summary>
    public Action? OnAnnounceRoom { get; set; }

    /// <summary>"Send" button on the chat input bar.</summary>
    public Action? OnSendChat { get; set; }

    /// <summary>Emoji icon next to the chat input.</summary>
    public Action? OnEmoji { get; set; }

    /// <summary>Chat input TextChanged — drives placeholder visibility.</summary>
    public Action? OnChatTextChanged { get; set; }

    /// <summary>Chat input KeyDown — Enter to send. Forwards the
    /// <see cref="KeyEventArgs"/> so the handler can read Key + check
    /// modifiers.</summary>
    public Action<KeyEventArgs>? OnChatKeyDown { get; set; }

    /// <summary>
    /// Cheap, synchronous "would closing this window cost something the user should be told
    /// about?". Kept separate from <see cref="ConfirmLeave"/> so the ordinary close — the vast
    /// majority — stays fully synchronous instead of taking a dispatcher hop.
    /// </summary>
    public Func<bool>? NeedsLeaveConfirm { get; set; }

    /// <summary>
    /// Ask the question, and answer true when the window may go. Only consulted after
    /// <see cref="NeedsLeaveConfirm"/> said there was something to ask.
    /// </summary>
    public Func<System.Threading.Tasks.Task<bool>>? ConfirmLeave { get; set; }

    /// <summary>What is selected in the room's chat.</summary>
    internal Controls.ChatSelection ChatPicked { get; }

    public LobbyWindow(MultiplayerSession session)
    {
        InitializeComponent();
        ChatPicked = Controls.ChatSelection.Attach(ChatLogPanel, ChatScroll, notice: true);
        _session = session;

        // Rounding, the TextOptions trio and the launcher chrome BEFORE the first layout, not at
        // Loaded: arriving at Loaded they threw the first measure away, and the room window was
        // measured up to three times inside its own Show(). Same values Loaded applies.
        App.PrepareBeforeShow(this);

        // Window-size scaling (Controls/UiScale.cs): the lobby content (Row 1,
        // below the fixed title bar) shrinks to fit smaller windows. sizeSource
        // is the window root grid (window-sized, so the LayoutTransform on the
        // content can't feed back into it); the title bar (Row 0) and the
        // MpAlertOverlay host (LobbyRootGrid) stay at base scale. ref 900x600 ≈
        // the default content footprint, so a default-sized window is 1.0.
        // 1180x760 is the design; a 1366x768 laptop has less than that once the taskbar is counted,
        // and the footer with every button in it is what would end up under it.
        var room = Services.ScreenRoom.WorkArea();
        Width = Math.Min(Width, room.Width);
        Height = Math.Min(Height, room.Height);
        LobbyRootGrid.SizeChanged += (_, _) => { ApplyRoomGeometry(); QueueFrost(); };
        LobbyLeftColumn.ScrollChanged += (_, _) => QueueFrost();
        LobbyPanels.SizeChanged += (_, _) => QueueFrost();
        UiScale.Attach(LobbyContentRoot, LobbyRootGrid, 900, 600);
    }

    // ------------------------------------------------------------------
    // XAML click handlers. All tiny forwarders to the public callbacks.
    // Same-named as the originals in MultiplayerTab.xaml so the XAML
    // Click="…" wiring in LobbyWindow.xaml resolves cleanly here.
    // ------------------------------------------------------------------

    // Title-bar minimise / maximise-restore / close + the maximize-glyph
    // swap are now owned by the shared controls:TitleBar (see Controls/
    // TitleBar.xaml.cs). Closing still routes through Window.Close(), so the
    // Closed handler's leave-room flow runs identically for ✕ / Esc / Alt+F4.

    // ------------------------------------------------------------------
    // Closing: ask before walking out of a live match
    // ------------------------------------------------------------------

    /// <summary>Set once the user has answered, or when the close is not theirs to approve.</summary>
    private bool _leaveConfirmSuppressed;

    /// <summary>
    /// Close without asking. Every PROGRAMMATIC close goes through here — being kicked, signing
    /// out, the tab tearing the room down — because those are not a decision the player is making
    /// and a confirmation box would be nonsense (worse: on the kick path it would ask them to
    /// approve something that has already happened).
    /// </summary>
    public void SuppressLeaveConfirm() => _leaveConfirmSuppressed = true;

    /// <summary>
    /// The guard has to be here, in <c>OnClosing</c>: the <c>Closed</c> event that MultiplayerTab
    /// hangs the leave-room flow off already runs with the window on its way out, far too late to
    /// change anyone's mind.
    ///
    /// <para>Cancel-then-reclose, because <c>OnClosing</c> is synchronous and the confirmation is
    /// an awaited <c>MpAlertOverlay</c>. The first pass always cancels; the answer arrives later
    /// and calls <see cref="Window.Close"/> again with the flag set. Anything that throws or is
    /// missing lets the close through — being unable to shut a window is worse than any warning
    /// it could have shown.</para>
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_leaveConfirmSuppressed
            && NeedsLeaveConfirm?.Invoke() == true
            && ConfirmLeave != null)
        {
            e.Cancel = true;
            _ = ConfirmThenCloseAsync();
            return;
        }

        base.OnClosing(e);
    }

    private async System.Threading.Tasks.Task ConfirmThenCloseAsync()
    {
        bool proceed;
        try { proceed = await ConfirmLeave!(); }
        catch { proceed = true; }

        if (!proceed) return;

        _leaveConfirmSuppressed = true;
        Close();
    }

    private void QuickStopButton_Click(object sender, RoutedEventArgs e) => OnStopQuickMatch?.Invoke();
    private void QuickRadminButton_Click(object sender, RoutedEventArgs e) => OnQuickRadminHelp?.Invoke();
    private void LeaveRoomButton_Click(object sender, RoutedEventArgs e) => OnLeaveRoom?.Invoke();
    private void ReadyButton_Click(object sender, RoutedEventArgs e) => OnReady?.Invoke();
    private void StartButton_Click(object sender, RoutedEventArgs e) => OnStart?.Invoke();
    private void InGameCancelButton_Click(object sender, RoutedEventArgs e) => OnInGameCancel?.Invoke();
    private void RejoinGameButton_Click(object sender, RoutedEventArgs e) => OnRejoinGame?.Invoke();
    private void RenameRoomButton_Click(object sender, RoutedEventArgs e) => OnRenameRoom?.Invoke();
    private void RoomSettingsButton_Click(object sender, RoutedEventArgs e) => OnRoomSettings?.Invoke();
    private void ClearChatButton_Click(object sender, RoutedEventArgs e) => OnClearChat?.Invoke();
    private void InvitePlayersButton_Click(object sender, RoutedEventArgs e) => OnInvitePlayers?.Invoke();
    private void PreflightRecordHelp_Click(object sender, RoutedEventArgs e) => OnRecordHelp?.Invoke();
    private void InGameSoloCopyButton_Click(object sender, RoutedEventArgs e) => OnCopyRoomCode?.Invoke();
    private void InGameSoloAnnounceButton_Click(object sender, RoutedEventArgs e) => OnAnnounceRoom?.Invoke();
    private void ChatSendButton_Click(object sender, RoutedEventArgs e) => OnSendChat?.Invoke();
    private void ChatEmojiButton_Click(object sender, RoutedEventArgs e) => OnEmoji?.Invoke();
    private void ChatInputBox_TextChanged(object sender, TextChangedEventArgs e) => OnChatTextChanged?.Invoke();
    private void ChatInputBox_KeyDown(object sender, KeyEventArgs e) => OnChatKeyDown?.Invoke(e);

    /// <summary>
    /// Copy the room code to the clipboard, flashing a confirmation on the button that
    /// asked for it. Pure UI with no session coupling, so unlike the other handlers it
    /// does the work here directly instead of forwarding to a MultiplayerTab callback.
    ///
    /// <para><b>Shared on purpose.</b> The free-slot row in the roster grew a Copy button
    /// of its own, and it has to copy the same string and confirm the same way. A second
    /// implementation is a second thing to keep in step, and the one that drifted would do
    /// it silently - a code that copies fine from the header and wrong from the row. The
    /// caller supplies its own captions, so there is no shared state to get wrong when the
    /// button is pressed again inside the flash.</para>
    /// </summary>
    public void CopyRoomCode(ContentControl button, object restoreContent, object confirmContent)
    {
        var code = RoomIdText.Text;
        if (string.IsNullOrWhiteSpace(code)) return;
        try { Clipboard.SetText(code); }
        catch { return; } // clipboard can be momentarily locked by another app

        button.Content = confirmContent;
        var revert = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
        revert.Tick += (_, _) =>
        {
            button.Content = restoreContent;
            revert.Stop();
        };
        revert.Start();
    }

    /// <summary>The prototype's clamp()s: they follow the window, so WPF needs them in code.</summary>
    private void ApplyRoomGeometry()
    {
        var w = LobbyRootGrid.ActualWidth;
        if (w <= 0) return;
        var text = Services.TextScale.CurrentFactor;
        static double Clamp(double low, double value, double high) => Math.Min(high, Math.Max(low, value));
        RoomHeaderStrip.Margin = new Thickness(28, Clamp(16, w * .022, 30), 28, 12);
        RoomTitleText.FontSize = Clamp(26, w * .031, 40) * text;
        RoomTitleText.LineHeight = RoomTitleText.FontSize * 1.12;
        RoomTitleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        RoomEloValue.FontSize = RoomPlaceValue.FontSize = Clamp(28, w * .03, 38) * text;
        RoomEloValue.LineHeight = RoomPlaceValue.LineHeight = RoomEloValue.FontSize;
        var three = TournamentMode && w >= 1400;
        // The column follows the text size: at 125 % a player's row left three letters of the name.
        var column = Math.Max(1, text) * (TeamMode ? Clamp(514, w * .55, 760)
            : !TournamentMode ? Clamp(300, w * .34, 440)
            : three ? Clamp(320, w * .26, 440)
            : Clamp(300, w * .32, 420));
        // The two teams stand side by side and take over half the window (162); the chat keeps a
        // width it can be read in, whatever the text size.
        if (TeamMode) column = Math.Min(column, Math.Max(480, w - 56 - TeamGap - 280));
        LobbyLeftGapDef.Width = new GridLength(TeamMode ? TeamGap : 16);
        DressTeamMode(TeamMode && (column / Math.Max(1, text) < 600 || LobbyRootGrid.ActualHeight < 700));
        if (Math.Abs(LobbyLeftColumnDef.Width.Value - column) > .5) LobbyLeftColumnDef.Width = new GridLength(column);
        LobbyMiddleColumnDef.Width = new GridLength(three ? Clamp(280, w * .23, 400) : 0);
        LobbyMiddleGapDef.Width = new GridLength(three ? 16 : 0);
        LobbyMiddleColumn.Visibility = three ? Visibility.Visible : Visibility.Collapsed;

        // From 1400 the two panels about the match get a column of their own (85).
        var target = three ? LobbyMiddlePanels : LobbyPanels;
        foreach (var panel in new FrameworkElement[] { RoomCountsPanel, RoomStakePanel })
        {
            if (ReferenceEquals(panel.Parent, target)) continue;
            ((Panel)panel.Parent).Children.Remove(panel);
            target.Children.Add(panel);
        }
    }

    /// <summary>The room is a bracket match: its columns are the ones of design 85.</summary>
    internal bool TournamentMode
    {
        get => _tournamentMode;
        set
        {
            if (_tournamentMode == value) return;
            _tournamentMode = value;
            ApplyRoomGeometry();
        }
    }

    private bool _tournamentMode;

    /// <summary>Between the two teams' column and the chat (162).</summary>
    private const double TeamGap = 14;

    /// <summary>The room draws its players in two teams side by side (162): a wide column, and the
    /// panels closer together so a 3v3 fits without scrolling.</summary>
    internal bool TeamMode
    {
        get => _teamMode;
        set
        {
            if (_teamMode == value) return;
            _teamMode = value;
            ApplyRoomGeometry();
        }
    }

    private bool _teamMode;

    /// <summary>The teams are drawn for the small window: two lines per player instead of three.</summary>
    internal bool TeamCompact { get; private set; }

    /// <summary>The rows are drawn differently from here on, so whoever draws them does it again.</summary>
    internal Action? TeamCompactChanged { get; set; }

    private bool _teamDressed;

    private void DressTeamMode(bool compact)
    {
        var changed = TeamCompact != compact;
        if (!changed && _teamDressed == TeamMode) return;
        _teamDressed = TeamMode;
        TeamCompact = compact;
        foreach (var panel in new[] { RoomResultPanel, RoomSoloPanel, RoomRecordPanel, RoomLanCard, RoomPlayersPanel, RoomCountsPanel, RoomStakePanel })
            if (TeamMode) panel.Margin = new Thickness(0, 0, 0, 8);
            else panel.ClearValue(MarginProperty);
        if (TeamMode) RoomPlayersPanel.Padding = compact ? new Thickness(12, 10, 12, 10) : new Thickness(16, 12, 16, 12);
        else RoomPlayersPanel.ClearValue(Border.PaddingProperty);
        if (TeamMode) RoomCountsPanel.Padding = new Thickness(16, 10, 16, 10);
        else RoomCountsPanel.ClearValue(Border.PaddingProperty);
        // The last one: the gap under it was all that made six players scroll.
        if (TeamMode) RoomCountsPanel.Margin = new Thickness(0);
        // Its label already says what it is, and in this column the round mark only took width.
        RoomCountsMark.Visibility = TeamMode ? Visibility.Collapsed : Visibility.Visible;
        RoomCountsLines.Margin = new Thickness(TeamMode ? 0 : 10, 0, 0, 0);
        RoomCountsBody.Margin = new Thickness(0, TeamMode ? 5 : 10, 0, 0);
        if (TeamMode) RoomCountsText.SetResourceReference(TextBlock.FontSizeProperty, "SetBodySize");
        else RoomCountsText.ClearValue(TextBlock.FontSizeProperty);
        // A room that has just changed its shape is drawn by whoever changed it.
        if (changed && TeamMode) TeamCompactChanged?.Invoke();
    }

    private bool _frostQueued;

    /// <summary>The frosted image under the panels. Coalesced, because a scroll and a layout can
    /// both ask for it in one frame, and it is a clip rather than a blur: nothing is drawn again.</summary>
    internal void QueueFrost()
    {
        if (_frostQueued) return;
        _frostQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _frostQueued = false;
            PaintFrost();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void PaintFrost()
    {
        var rects = new List<Rect>();
        if (RoomChatPanel.IsVisible && RoomChatPanel.ActualHeight > 0)
            rects.Add(RoomChatPanel.TransformToVisual(LobbyRootGrid).TransformBounds(new Rect(RoomChatPanel.RenderSize)));
        if (LobbyLeftColumn.IsVisible)
        {
            // Only what the scroller shows: a panel scrolled away must not leave its frost behind.
            var viewport = LobbyLeftColumn.TransformToVisual(LobbyRootGrid).TransformBounds(new Rect(LobbyLeftColumn.RenderSize));
            foreach (FrameworkElement panel in LobbyPanels.Children)
            {
                if (!panel.IsVisible || panel.ActualHeight <= 0) continue;
                var rect = panel.TransformToVisual(LobbyRootGrid).TransformBounds(new Rect(panel.RenderSize));
                rect.Intersect(viewport);
                if (!rect.IsEmpty) rects.Add(rect);
            }
        }
        if (LobbyMiddleColumn.IsVisible)
        {
            var viewport = LobbyMiddleColumn.TransformToVisual(LobbyRootGrid).TransformBounds(new Rect(LobbyMiddleColumn.RenderSize));
            foreach (FrameworkElement panel in LobbyMiddlePanels.Children)
            {
                if (!panel.IsVisible || panel.ActualHeight <= 0) continue;
                var rect = panel.TransformToVisual(LobbyRootGrid).TransformBounds(new Rect(panel.RenderSize));
                rect.Intersect(viewport);
                if (!rect.IsEmpty) rects.Add(rect);
            }
        }
        Controls.ModDialogChrome.FrostRects(LobbyRootGrid, rects, 14);
    }

    /// <summary>The list of copies of the room's mod (design 172).</summary>
    public Action? OnPickCopy { get; set; }

    private void RoomCopyChip_Click(object sender, RoutedEventArgs e) => OnPickCopy?.Invoke();

    private void CopyRoomIdButton_Click(object sender, RoutedEventArgs e)
        => OnCopyCodeChip?.Invoke();

    private void RoomSecondaryButton_Click(object sender, RoutedEventArgs e) => OnFooterSecondary?.Invoke();
    private void RoomForceStartLink_Click(object sender, RoutedEventArgs e) => OnForceStart?.Invoke();
    private void RoomLanAction_Click(object sender, RoutedEventArgs e) => OnLanSetup?.Invoke();

    /// <summary>Checked/Unchecked rather than Click: a keyboard toggle and an accessibility tool's
    /// Toggle change the state without a click. A repaint that sets the same state raises nothing,
    /// and one that changes it reports what the setting already is, which changes nothing.</summary>
    private void RoomLanSwitch_Changed(object sender, RoutedEventArgs e) => OnLanSwitch?.Invoke(RoomLanSwitch.IsChecked == true);
    private void RoomViewBracketButton_Click(object sender, RoutedEventArgs e) => OnViewBracket?.Invoke();
    private void RematchButton_Click(object sender, RoutedEventArgs e) => OnRematch?.Invoke();
    private void RoomHistoryLink_Click(object sender, RoutedEventArgs e) => OnOpenHistory?.Invoke();
    private void RoomRecordMute_Click(object sender, RoutedEventArgs e) => OnMuteRecordReminder?.Invoke();
}
