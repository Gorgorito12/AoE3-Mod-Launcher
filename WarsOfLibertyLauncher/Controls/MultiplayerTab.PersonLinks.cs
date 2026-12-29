using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>The players that can be pressed (design 164): who wrote a message, the box of whoever is in
/// a room, and the rows of the small ranking.</summary>
public partial class MultiplayerTab
{
    /// <summary>Whoever wrote in the global chat and is not connected, so their badge can still be drawn:
    /// from the server, or seen here before they left. They are in no list, no count and no mention.</summary>
    private readonly Dictionary<string, OnlinePlayer> _absentAuthors = new(StringComparer.Ordinal);

    /// <summary>The authors of the first lines who are not connected (<c>authors</c> of
    /// <c>global_state</c>). An older server sends none.</summary>
    private void ReadChatAuthors(JsonElement frame)
    {
        if (!frame.TryGetProperty("authors", out var all) || all.ValueKind != JsonValueKind.Array) return;
        foreach (var one in all.EnumerateArray()) KeepChatAuthor(one);
    }

    private void KeepChatAuthor(JsonElement author)
    {
        if (author.ValueKind != JsonValueKind.Object) return;
        var read = ReadPlayer(author);
        if (read.UserId.Length > 0) _absentAuthors[read.UserId] = read;
    }

    /// <summary>Whether a press on this player can open a profile. Never in a sample screen, which has no
    /// session to ask with.</summary>
    private bool MayOpenProfile(string? userId)
        => _session?.Status == MultiplayerSession.SessionStatus.SignedIn
           && ProfileLinkRule.Decide(userId, _session.CurrentUser?.Id) != ProfileLinkRule.Target.None;

    /// <summary>What a press on a player says it does.</summary>
    private string ProfileTip(string? userId, string? name)
        => ProfileLinkRule.Decide(userId, _session?.CurrentUser?.Id) == ProfileLinkRule.Target.Own
            ? Strings.Get("MpProfileOwnTip") : Strings.Format("MpProfileOpenTip", name ?? "");

    private static SocialPerson PersonNamed(string id, string? name, string? login, string? avatarUrl)
        => new() { UserId = id, DisplayName = name ?? "", Login = login ?? "", AvatarUrl = avatarUrl };

    /// <summary>
    /// The photo and the name over a message: a press opens the person's menu, one's own the profile. With
    /// a server without friends there is no menu, and it opens theirs. The face and the name as they are
    /// when they lead nowhere.
    /// </summary>
    private FrameworkElement BuildChatWho(TextBlock name, Grid? face, double textStart, string? userId, string login, string? avatarUrl)
    {
        var own = !string.IsNullOrEmpty(userId) && (userId == _session?.CurrentUser?.Id || userId == _social?.Me);
        var menu = !own && _social != null && !string.IsNullOrEmpty(userId);
        if (!menu && !MayOpenProfile(userId))
        {
            if (face == null) return name;
            var plain = new Grid();
            plain.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(textStart) });
            plain.ColumnDefinitions.Add(new ColumnDefinition());
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(name, 1);
            plain.Children.Add(face);
            plain.Children.Add(name);
            return plain;
        }
        var person = PersonNamed(userId!, login, login, avatarUrl);
        var who = ChatWho.Build(name, face, ChatFaceSize, textStart, menu ? Strings.Format("FrMoreFor", login) : ProfileTip(userId, login));
        AutomationProperties.SetAutomationId(who, "ChatWho:" + userId);
        if (menu) HangMenu(who, () => PersonMenu(person, filled: true), left: true);
        else
        {
            who.Click += (_, _) => OpenProfileOf(userId, login, login, avatarUrl);
            who.ContextMenuOpening += (_, e) =>
            {
                e.Handled = true;
                OpenProfileOf(userId, login, login, avatarUrl);
            };
        }
        return who;
    }

    /// <summary>All of a player's box as one button to their profile, with their menu on the right click.
    /// Null when it would lead nowhere, and the caller draws the box alone.</summary>
    private Button? BuildPersonPress(FrameworkElement content, string style, SocialPerson person)
    {
        if (!MayOpenProfile(person.UserId)) return null;
        var name = MessagesView.NameOf(person);
        var tip = ProfileTip(person.UserId, name);
        var press = new Button { Content = content, ToolTip = TooltipHelper.Wrap(tip), ContextMenu = PersonMenu(person) };
        press.SetResourceReference(StyleProperty, style);
        AutomationProperties.SetName(press, tip);
        AutomationProperties.SetAutomationId(press, "Person:" + person.UserId);
        press.Click += (_, _) => OpenProfileOf(person.UserId, name, person.Login, person.AvatarUrl);
        return press;
    }
}
