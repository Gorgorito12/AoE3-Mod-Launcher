using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>Who is in the room now, which decides what it can become.</summary>
/// <param name="Players">Without those who watch.</param>
/// <param name="OldLaunchers">The line naming who has a launcher that cannot follow a change of kind,
/// seats or rules, or null when everybody's can.</param>
public sealed record RoomSettingsPeople(int Players, int Watching, int Team1, int Team2, string? OldLaunchers = null);

/// <summary>An open room whose settings this window changes, and how it reaches it.</summary>
/// <param name="Save">Sends the change: null once the server kept it, or why it did not.</param>
public sealed record RoomSettingsSession(
    RoomSettingsState Room,
    Func<RoomSettingsPeople> People,
    Func<RoomSettingsState, string> KindText,
    Func<RoomSettingsRequest, Task<string?>> Save);

/// <summary>
/// The same window over a room that is already open (design 162, F): "Room settings". Everybody is
/// inside with one mod, so that one is shown and not chosen; there is no network to check any more;
/// and in their place it says what will happen when it is saved, choice by choice.
/// </summary>
public partial class CreateLobbyDialog
{
    private readonly RoomSettingsSession? _edit;
    private bool _closed;

    /// <summary>What each choice says when it is on: being off borrows its tooltip to say why.</summary>
    private readonly Dictionary<Button, object?> _ownTips = new();

    private void OpenOver(RoomSettingsSession edit)
    {
        Closed += (_, _) => _closed = true;
        _fingerprint = FingerprintState.Ok;
        FingerprintRow.Visibility = Visibility.Collapsed;
        ModFixedText.Text = Strings.Get("RoomSetModFixed");
        ModFixedText.Visibility = Visibility.Visible;
        ModChevron.Visibility = Visibility.Collapsed;
        ModPickButton.IsHitTestVisible = false;
        ModPickButton.Focusable = false;
        NetCard.Visibility = Visibility.Collapsed;
        SeatsSum.Visibility = Visibility.Collapsed;
        SaveLabel.Text = Strings.Get("RoomSetWhenSaved");
        SaveCard.Visibility = Visibility.Visible;

        var room = edit.Room;
        _kind = room.Kind;
        KindRow.Selected = _kind;
        _spectatorSlots = room.SpectatorSlots;
        // A casual room's seats count the ones for watching.
        if (!room.Competitive) _casualSeats = room.MaxPlayers;
        MaxPlayersRow.Selected = _casualSeats;
        _casualRules = room.GameRules;
        RoomTitleBox.Text = room.Title;
        RoomTitleBox.CaretIndex = room.Title.Length;
        SelectAccess(room.Access);
    }

    /// <summary>What the room was, for a kind the host comes back to: nothing changed, then. A casual
    /// room it was not opens with the seats the format had, or as many as are inside.</summary>
    private void TakeSizeOf(RoomFormat kind, RoomSettingsSession edit)
    {
        var people = edit.People();
        if (kind == RoomFormat.Casual)
            _casualSeats = Math.Max(edit.Room.Competitive ? RoomSize : edit.Room.MaxPlayers,
                Math.Max(MinRoomPlayers, people.Players + people.Watching));
        _spectatorSlots = kind == edit.Room.Kind ? edit.Room.SpectatorSlots : 0;
        MaxPlayersRow.Selected = _casualSeats;
    }

    private RoomSettingsPlan? CurrentPlan()
    {
        if (_edit is not { } edit) return null;
        var people = edit.People();
        return new RoomSettingsPlan(edit.Room,
            new RoomSettingsState(RoomTitleBox.Text ?? "", _kind, RoomSize - _spectatorSlots, _spectatorSlots, _casualRules,
                Access, Access == RoomAccess.Password ? CurrentPassword() : ""),
            people.Players + people.Watching, people.Team1, people.Team2);
    }

    /// <summary>Somebody came in or left while this was open. After the save it is the tab that knows
    /// the room, and this window is on its way out.</summary>
    internal void PeopleChanged()
    {
        if (!_busy && !_closed) Refresh();
    }

    /// <summary>The countdown began, or the room is no longer the viewer's: nothing here can be saved.</summary>
    internal void Withdraw()
    {
        if (!_closed) Close();
    }

    /// <summary>The choices that are off, and why. Nobody is thrown out by a click here: what does not
    /// fit who is inside cannot be picked at all.</summary>
    private void RefreshWhatFits(RoomSettingsSession edit)
    {
        var people = edit.People();
        var inside = people.Players + people.Watching;
        var old = people.OldLaunchers;

        var small = new List<string>();
        foreach (var (button, kind) in KindRow.Buttons.Zip(Kinds))
        {
            var fits = kind == RoomFormat.Casual || RoomSettingsPlan.Fits(RoomFormats.PlayersFor(kind), people.Players);
            if (!fits) small.Add(Strings.Get(RoomFormats.LabelKey(kind)!));
            Allow(button, fits && RoomFormats.PlayersFor(kind) <= _lobbyMaxPlayers, kind == _kind);
        }
        foreach (var (button, seats) in MaxPlayersRow.Buttons.Select((b, i) => (b, i + MinRoomPlayers)))
            Allow(button, seats <= _lobbyMaxPlayers && RoomSettingsPlan.Fits(seats, inside), seats == _casualSeats);
        GameRulesCombo.IsEnabled = old == null;
        ToolTipService.SetShowOnDisabled(GameRulesCombo, true);
        GameRulesCombo.ToolTip = old == null ? null : TooltipHelper.Wrap(old);

        KindFits.Text = old ?? (small.Count == 0 ? "" : Strings.Format("RoomSetTooSmall", people.Players, NameList.Join(small)));
        KindFits.Visibility = KindFits.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        void Allow(Button button, bool fits, bool current)
        {
            button.IsEnabled = current || (fits && old == null);
            ToolTipService.SetShowOnDisabled(button, true);
            if (!_ownTips.ContainsKey(button)) _ownTips[button] = button.ToolTip;
            button.ToolTip = button.IsEnabled ? _ownTips[button] : TooltipHelper.Wrap(old ?? Strings.Format("RoomSetInside", inside));
        }
    }

    /// <summary>The cards of this mode that a choice shows or hides, and their gaps.</summary>
    private void RefreshEditCards()
    {
        MaxPlayersBlock.Margin = new Thickness(0, 0, 0, _observersUnlocked ? 14 : 0);
        ObserversBlock.Margin = new Thickness(0);
        SeatsCard.Visibility = !Competitive || _observersUnlocked ? Visibility.Visible : Visibility.Collapsed;
        GameCard.Margin = new Thickness(0, SeatsCard.Visibility == Visibility.Visible ? 14 : 0, 0, 0);
        // One text about the rules: what they do, or why they are not chosen.
        GameRulesDescription.Visibility = Competitive ? Visibility.Collapsed : Visibility.Visible;
        GameHint.Visibility = Competitive ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshSaveLines(RoomSettingsPlan plan)
    {
        var lines = plan.Lines().Select(LineText).ToList();
        var none = lines.Count == 0;
        if (none) lines.Add(Strings.Get("RoomSetNothing"));
        // Only when it reads differently: a screen reader says this card again every time it changes.
        if (SaveLines.Tag is string shown && shown == string.Join("\n", lines)) return;
        SaveLines.Tag = string.Join("\n", lines);
        SaveLines.Children.Clear();
        foreach (var text in lines)
        {
            var line = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(17) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(new Ellipse
            {
                Width = 7, Height = 7, Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Fill = new SolidColorBrush(none ? Color.FromRgb(0x61, 0x77, 0x9A) : Color.FromRgb(0x5A, 0xA2, 0xF5)),
            });
            var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xE4, 0xEE, 0xFB)) };
            words.SetResourceReference(TextBlock.FontSizeProperty, "DialogBodySize");
            ModDialogChrome.SetTightLine(1.45, words);
            Grid.SetColumn(words, 1);
            line.Children.Add(words);
            SaveLines.Children.Add(line);
        }
    }

    private string LineText(RoomSettingsLine line)
        => line.KindArg is { } room ? Strings.Format(line.Key, _edit!.KindText(room))
            : line.RulesArg is { } rules ? Strings.Format(line.Key, Strings.Get(LanAutoStartArgs.RulesLabelKey(rules)).TrimEnd('.'))
            : Strings.Get(line.Key);

    private async Task SaveSettingsAsync(RoomSettingsSession edit)
    {
        if (CurrentPlan() is not { Changed: true } plan || CurrentError() != null || _busy) return;
        _busy = true;
        RefreshFooter();
        CreateButton.Content = Strings.Get("RoomSetSaving");
        CreateButton.Opacity = 1;
        var refused = await edit.Save(plan.Request());
        if (_closed) return;
        if (refused == null)
        {
            DialogResult = true;
            return;
        }
        _busy = false;
        CreateButton.ClearValue(OpacityProperty);
        CreateButton.Content = Strings.Get("RoomSetSave");
        // Somebody may have come in meanwhile, and that be the reason.
        Refresh();
        ErrorText.Text = refused;
        ErrorText.Visibility = Visibility.Visible;
    }
}
