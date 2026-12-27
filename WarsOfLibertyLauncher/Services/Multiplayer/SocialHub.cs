using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The player's friends, requests, blocks, conversations and settings: one copy, kept by the
/// multiplayer tab whether or not the Friends window is open, because the counter by the bell, the
/// players panel, the chat and the cards all read it.
///
/// <para>Every change goes through here: ask the server, then change the copy, then
/// <see cref="Changed"/>. A refused action throws and leaves the copy as it was. UI thread only.</para>
/// </summary>
internal sealed class SocialHub
{
    private readonly ISocialApi _api;
    private readonly Func<string, PlayerPresence?> _presence;
    private readonly Dictionary<string, SocialPerson> _friends = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SocialPerson> _incoming = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SocialPerson> _outgoing = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SocialPerson> _blocked = new(StringComparer.Ordinal);

    internal SocialHub(ISocialApi api, string? me, Func<string, PlayerPresence?>? presence = null)
    {
        _api = api;
        Me = me;
        _presence = presence ?? (_ => null);
    }

    internal string? Me { get; }

    /// <summary>The server's list has been read at least once.</summary>
    internal bool Loaded { get; private set; }

    internal event Action? Changed;

    internal IReadOnlyCollection<SocialPerson> Friends => _friends.Values;
    internal IReadOnlyCollection<SocialPerson> Incoming => _incoming.Values;
    internal IReadOnlyCollection<SocialPerson> Outgoing => _outgoing.Values;
    internal IReadOnlyCollection<SocialPerson> Blocked => _blocked.Values;
    internal List<MessageConversation> Conversations { get; private set; } = new();
    internal SocialSettings Settings { get; private set; } = new();

    internal int Unread => MessagesView.Unread(Conversations);

    /// <summary>What the counter by the bell says: messages to read and requests to answer.</summary>
    internal int Waiting => Unread + _incoming.Count;

    internal bool IsFriend(string? id) => id != null && _friends.ContainsKey(id);
    internal bool IsBlocked(string? id) => id != null && _blocked.ContainsKey(id);
    internal PlayerPresence? PresenceOf(string id) => _presence(id);

    /// <summary>How many friends are connected now. It changes with no <see cref="Changed"/>: nothing of
    /// the hub's did, only where they are.</summary>
    internal int OnlineFriends => _friends.Keys.Count(id => _presence(id) != null);

    internal FriendState StateOf(string? id)
        => id == null ? FriendState.None
            : _friends.ContainsKey(id) ? FriendState.Friend
            : _incoming.ContainsKey(id) ? FriendState.Incoming
            : _outgoing.ContainsKey(id) ? FriendState.Outgoing
            : FriendState.None;

    internal async Task LoadAsync()
    {
        var data = await _api.GetSocialAsync();
        static void Fill(Dictionary<string, SocialPerson> into, IEnumerable<SocialPerson>? from)
        {
            into.Clear();
            foreach (var p in from ?? Enumerable.Empty<SocialPerson>()) into[p.UserId] = p;
        }
        Fill(_friends, data.Friends);
        Fill(_incoming, data.Incoming);
        Fill(_outgoing, data.Outgoing);
        Fill(_blocked, data.Blocked);
        Conversations = MessagesView.Ordered(data.Conversations);
        Settings = data.Settings ?? new SocialSettings();
        Loaded = true;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------- friends

    internal async Task<FriendState> AddFriendAsync(SocialPerson person)
        => Put(person, FriendsView.ParseState((await _api.AddFriendAsync(person.UserId)).State));

    internal async Task<FriendState> RemoveFriendAsync(SocialPerson person)
        => Put(person, FriendsView.ParseState((await _api.RemoveFriendAsync(person.UserId)).State));

    /// <summary>A frame of the server: the other one asked, accepted, or ended it. Returns what the
    /// two were before, so the caller can tell news from an echo.</summary>
    internal FriendState OnFriendUpdate(FriendUpdateFrame frame)
    {
        if (frame.User is not { UserId.Length: > 0 } person) return FriendState.None;
        var before = StateOf(person.UserId);
        Put(person, FriendsView.ParseState(frame.State));
        return before;
    }

    private FriendState Put(SocialPerson person, FriendState state)
    {
        _friends.Remove(person.UserId);
        _incoming.Remove(person.UserId);
        _outgoing.Remove(person.UserId);
        var into = state switch
        {
            FriendState.Friend => _friends,
            FriendState.Incoming => _incoming,
            FriendState.Outgoing => _outgoing,
            _ => null,
        };
        if (into != null) into[person.UserId] = person;
        Changed?.Invoke();
        return state;
    }

    /// <summary>Blocking also ends the friendship, on both sides (the server does the same).</summary>
    internal async Task BlockAsync(SocialPerson person)
    {
        await _api.BlockAsync(person.UserId);
        _blocked[person.UserId] = person;
        if (Conversations.FirstOrDefault(c => c.UserId == person.UserId) is { } said) said.Unread = 0;
        Put(person, FriendState.None);
    }

    internal async Task UnblockAsync(SocialPerson person)
    {
        await _api.UnblockAsync(person.UserId);
        _blocked.Remove(person.UserId);
        Changed?.Invoke();
    }

    internal async Task SaveAsync(SocialSettings change)
    {
        Settings = await _api.SaveSocialAsync(change);
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------- messages

    internal Task<MessagePageResponse> PageAsync(string userId, long? before = null)
        => _api.GetMessagesWithAsync(userId, before);

    internal async Task<DirectMessage?> SendAsync(SocialPerson person, string body, long? replyTo = null)
    {
        var sent = (await _api.SendMessageAsync(person.UserId, body, replyTo)).Message;
        if (sent != null) OnMessage(person, sent, reading: true);
        return sent;
    }

    /// <summary>A message arrived, or went: its conversation moves up.</summary>
    internal void OnMessage(SocialPerson other, DirectMessage message, bool reading)
    {
        Conversations = MessagesView.WithMessage(Conversations, other, message, Me, reading);
        Changed?.Invoke();
    }

    /// <summary>What this person wrote was seen, up to one message.</summary>
    internal async Task ReadAsync(string userId, long upTo)
    {
        if (Conversations.FirstOrDefault(c => c.UserId == userId) is not { Unread: > 0 } said) return;
        said.Unread = 0;
        Changed?.Invoke();
        await _api.ReadMessagesAsync(userId, upTo);
    }
}
