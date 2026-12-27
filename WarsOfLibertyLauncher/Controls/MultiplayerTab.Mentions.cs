using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// "@name" in the global chat: the list that opens while a name is being typed, the marked line of
/// whoever is named, and what tells them. The rules are <see cref="MentionText"/>'s.
///
/// <para>The list is part of the panel, over the last messages, and not a <c>Popup</c>: a popup has a
/// window of its own, so it would neither follow the page's scale nor move with it.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The tag of a line that names the player, so the tests find it.</summary>
    internal const string MentionedLineTag = "ChatMentionsMe";

    /// <summary>Who wrote in this chat, since the server accepts a mention of them too.</summary>
    private readonly Dictionary<string, MentionCandidate> _chatAuthors = new(StringComparer.Ordinal);

    private IReadOnlyList<MentionCandidate> _mentionOffer = Array.Empty<MentionCandidate>();
    private int _mentionIndex;

    /// <summary>What Escape closed: the list stays shut until that name is typed over.</summary>
    private int _mentionDismissedAt = -1;

    private string? MentionViewerId => _session?.CurrentUser?.Id ?? (_demoRooms ? DemoViewerId : null);

    private IEnumerable<MentionCandidate> MentionPeople()
    {
        var online = new HashSet<string>(StringComparer.Ordinal);
        foreach (var u in _globalOnlineUsers)
        {
            if (string.IsNullOrEmpty(u.UserId) || string.IsNullOrEmpty(u.Login)) continue;
            online.Add(u.UserId);
            yield return new MentionCandidate(u.UserId, u.Login, u.AvatarUrl);
        }
        foreach (var author in _chatAuthors.Values)
            if (!online.Contains(author.UserId)) yield return author;
    }

    private void RememberChatAuthor(string? userId, string login, string? avatarUrl)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(login)) return;
        _chatAuthors[userId] = new MentionCandidate(userId, login, avatarUrl, Online: false);
    }

    /// <summary>Open, refresh or close the list for what is in the box now.</summary>
    internal void RefreshMentionList()
    {
        var typing = MentionText.Typing(GlobalChatInput.Text, GlobalChatInput.CaretIndex);
        if (typing == null) _mentionDismissedAt = -1;
        if (typing is not { } name || name.Start == _mentionDismissedAt)
        {
            CloseMentionList();
            return;
        }
        _mentionOffer = MentionText.Offer(name.Query, MentionPeople(), MentionViewerId);
        _mentionIndex = 0;
        RenderMentionList();
    }

    private void CloseMentionList()
    {
        _mentionOffer = Array.Empty<MentionCandidate>();
        RenderMentionList();
    }

    private void RenderMentionList()
    {
        MentionRows.Children.Clear();
        MentionList.Visibility = _mentionOffer.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < _mentionOffer.Count; i++) MentionRows.Children.Add(BuildMentionRow(i));
    }

    private Border BuildMentionRow(int index)
    {
        var person = _mentionOffer[index];
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var disc = BuildAvatarDisc(person.Login, person.AvatarUrl, 20);
        disc.Margin = new Thickness(0, 0, 8, 0);
        grid.Children.Add(disc);
        var name = new TextBlock
        {
            Text = person.Login,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "MpTextPrimary");
        name.SetResourceReference(TextBlock.FontSizeProperty, "MpBodySize");
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        if (person.Online)
        {
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 6, Height = 6, Margin = new Thickness(8, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "MpOk");
            Grid.SetColumn(dot, 2);
            grid.Children.Add(dot);
        }
        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(8, 5, 8, 5),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };
        if (index == _mentionIndex) row.SetResourceReference(Border.BackgroundProperty, "MpActionSoftBg");
        System.Windows.Automation.AutomationProperties.SetName(row, person.Login);
        // Down and not up: the click would first take the focus from the box, and that closes the list.
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            ChooseMention(index);
        };
        return row;
    }

    internal void ChooseMention(int index)
    {
        if (index < 0 || index >= _mentionOffer.Count) return;
        var (text, caret) = MentionText.Complete(GlobalChatInput.Text, GlobalChatInput.CaretIndex, _mentionOffer[index].Login);
        GlobalChatInput.Text = text;
        GlobalChatInput.CaretIndex = caret;
        CloseMentionList();
        GlobalChatInput.Focus();
    }

    /// <summary>The keys the list takes while it is open. Preview, so Enter chooses instead of sending.</summary>
    private void GlobalChatInput_PreviewKeyDown(object sender, KeyEventArgs e)
        => e.Handled = MentionKey(e.Key) || (e.Key == Key.Escape && GlobalReplyBar.Cancel());

    internal bool MentionKey(Key key)
    {
        if (_mentionOffer.Count == 0) return false;
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                _mentionIndex = (_mentionIndex + (key == Key.Down ? 1 : _mentionOffer.Count - 1)) % _mentionOffer.Count;
                RenderMentionList();
                return true;
            case Key.Enter:
            case Key.Tab:
                ChooseMention(_mentionIndex);
                return true;
            case Key.Escape:
                _mentionDismissedAt = MentionText.Typing(GlobalChatInput.Text, GlobalChatInput.CaretIndex)?.Start ?? -1;
                CloseMentionList();
                return true;
            default:
                return false;
        }
    }

    private void GlobalChatInput_SelectionChanged(object sender, RoutedEventArgs e) => RefreshMentionList();

    private void GlobalChatInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CloseMentionList();

    /// <summary>Whether a line from the server names the player.</summary>
    private bool MentionsMe(JsonElement line)
    {
        if (MentionViewerId is not { Length: > 0 } me) return false;
        return line.TryGetProperty("mentions", out var ids) && ids.ValueKind == JsonValueKind.Array
            && ids.EnumerateArray().Any(id => id.ValueKind == JsonValueKind.String && id.GetString() == me);
    }

    /// <summary>A mention that comes from being answered, whether or not the line names the player.</summary>
    private bool AnswersMe(JsonElement line)
        => ReplyIn(line) is { UserId.Length: > 0 } said && said.UserId == MentionViewerId;

    /// <summary>The whole line is marked: its text is a box that can be selected, which has one colour.
    /// The rim and the inset come out of the photo's column, so the text stays under the others.</summary>
    private static Border MarkMention(Grid row)
    {
        row.ColumnDefinitions[0].Width = new GridLength(ChatTextStart - 3);
        var mark = new Border
        {
            Tag = MentionedLineTag,
            Margin = new Thickness(0, row.Margin.Top + 2, 0, 2),
            Padding = new Thickness(1, 4, 4, 5),
            BorderThickness = new Thickness(2, 0, 0, 0),
            CornerRadius = new CornerRadius(4),
            Child = row,
        };
        row.Margin = new Thickness(0);
        mark.SetResourceReference(Border.BackgroundProperty, "MpActionSoftBg");
        mark.SetResourceReference(Border.BorderBrushProperty, "MpAction");
        return mark;
    }

    /// <summary>Whether the player has the global chat in front of them right now.</summary>
    private bool WatchingGlobalChat
        => IsVisible && GlobalChatPanel.IsVisible && Window.GetWindow(this) is { IsActive: true, WindowState: not WindowState.Minimized };

    private void AlertMention(JsonElement line)
    {
        var from = line.TryGetProperty("userId", out var u) ? u.GetString() ?? "" : "";
        var login = line.TryGetProperty("login", out var l) ? l.GetString() ?? "" : "";
        var body = line.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        var alert = MessagesView.ForMention(IsBlocked(from), WatchingGlobalChat);
        // Ambient, like the card's cause: "Do not disturb" silences both.
        if (alert.Sound) SoundService.Play(SoundService.SoundKind.Notification, ambient: true);
        if (!alert.Card) return;
        _showAppToast?.Invoke(new AppToast.ToastOptions(
            AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Format(AnswersMe(line) ? "ReplyToastTitle" : "MentionToastTitle", login), body,
            new[]
            {
                new AppToast.ToastAction(Strings.Get("MentionToastOpen"), AppToast.ToastButton.Solid, () =>
                {
                    _bringMultiplayerToFront?.Invoke();
                    ShowPanelTab(players: false);
                    SetChatFolded(false);
                    ScrollGlobalChatToEnd();
                }),
            },
            Cause: ToastCause.News, Person: ToastPersonOf(from, login)));
    }
}
