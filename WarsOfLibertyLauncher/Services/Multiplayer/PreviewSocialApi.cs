using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The Friends window with nobody behind it (<c>--preview-dialog=friends:a</c>…): sample people that
/// answer like the server, so every state can be looked at. Variants: a = the friends, b = the
/// longest names and words, c = somebody blocked, d = nobody yet, e = private messages off, f = the
/// server did not answer, g = a send that is refused, h = the last thing said is one's own,
/// i = appearing offline, j = somebody who asks to be a friend, k = nobody chosen, l = the player's own
/// room open, m = the account's panel. Those of design 168 (n to w) are in <see cref="PreviewSocialPlay"/>.
/// </summary>
internal sealed class PreviewSocialApi : ISocialApi
{
    internal const string Me = "me";

    private readonly string _variant;
    private readonly List<DirectMessage> _messages = new();
    private readonly Dictionary<string, string> _state = new();
    private readonly HashSet<string> _blocked = new();
    private readonly Dictionary<string, long> _readUpTo = new();
    private readonly SocialSettings _settings;

    internal PreviewSocialApi(string variant, DateTimeOffset now)
    {
        _variant = variant;
        _settings = new SocialSettings
        {
            MessagesFrom = variant == "e" ? SocialSettings.None : SocialSettings.All,
            InvitesFrom = SocialSettings.All,
            AppearOffline = variant == "i",
        };
        if (variant == "d") return;

        foreach (var id in new[] { Id + "Kaiser", Id + "Aluclown", Id + "Malinche", Id + "Bicorne", Id + "TercioViejo" }) _state[id] = "friends";
        _state[Id + "Cuzco"] = "incoming";
        _state[Id + "Almirante"] = "outgoing";
        _blocked.Add(Id + "Zanjón");
        foreach (var name in PreviewSocialPlay.MoreFriends(variant)) _state[Id + name] = "friends";

        void Say(string who, int minutesAgo, bool mine, string body) => _messages.Add(new DirectMessage
        {
            FromId = mine ? Me : who, ToId = mine ? who : Me, Body = body,
            CreatedAt = now.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds(),
        });

        const int day = 24 * 60;
        Say(Id + "Kaiser", day + 65, false, "Buenas, ¿jugamos la revancha mañana?");
        Say(Id + "Kaiser", day + 62, true, "Dale. ¿A qué hora puedes?");
        Say(Id + "Kaiser", day + 61, false, "Después de las 8");
        Say(Id + "Kaiser", day + 60, false, "Y si quieres traigo a Malinche para un 2v2");
        Say(Id + "Kaiser", 24, true, "Ya estoy, abro la sala en un momento. Tengo que cerrar un par de cosas antes y configurar Radmin, que hoy me dio problemas.");
        Say(Id + "Kaiser", 22, false, "Tranquilo, espero");
        Say(Id + "Kaiser", 3, false, "¿Listo?");
        Say(Id + "Kaiser", 2, false, "La sala es la de siempre, sin contraseña");
        Say(Id + "Malinche", 41, false, "gg, muy buena partida");
        Say(Id + "Malinche", 40, false, "Mañana te paso la grabación");
        Say(Id + "Bicorne", 180, true, "Gracias por el mapa, quedó muy bien");
        Say(Id + "Rioplatense", day + 300, false, "¿La práctica de 3v3 sigue en pie?");
        Say(Id + "TercioViejo", 6 * day, true, "Nos vemos en el torneo");
        if (variant == "b")
        {
            _state[Id + "ElGranCapitanDeLosTerciosDeFlandes"] = "friends";
            _state[Id + "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW"] = "incoming";
            Say(Id + "ElGranCapitanDeLosTerciosDeFlandes", 1, false, "Esteesunmensajesinningunespacioparaverquepasacuandounapalabranocabeenlalineayhayquecortarlaenalgunsitio");
            Say(Id + "ElGranCapitanDeLosTerciosDeFlandes", 1, true, "https://github.com/Gorgorito12/AoE3-Mod-Launcher/releases");
        }
        _messages.Sort((x, y) => x.CreatedAt.CompareTo(y.CreatedAt));
        for (var i = 0; i < _messages.Count; i++) _messages[i].Id = i + 1;
        void Answers(string body, string said)
        {
            if (_messages.FirstOrDefault(m => m.Body == body) is { } answer && _messages.FirstOrDefault(m => m.Body.StartsWith(said, StringComparison.Ordinal)) is { } to)
                answer.Reply = QuoteOf(to.Id);
        }
        // One each way, and one as long as they come.
        Answers("Después de las 8", "Dale.");
        Answers("Ya estoy, abro la sala en un momento. Tengo que cerrar un par de cosas antes y configurar Radmin, que hoy me dio problemas.", "Y si quieres");
        Answers("Tranquilo, espero", "Ya estoy, abro");
        Answers("https://github.com/Gorgorito12/AoE3-Mod-Launcher/releases", "Esteesun");
        if (variant == "c")
        {
            _state.Remove(Id + "Kaiser");
            _blocked.Add(Id + "Kaiser");
        }
        foreach (var m in _messages.Where(m => m.FromId is not (Id + "Malinche" or Id + "Rioplatense"))) _readUpTo[m.FromId] = long.MaxValue;
    }

    /// <summary>The ids of the other samples (rooms, chat, ranking), so the same people are friends there.</summary>
    private const string Id = "demo-";

    private static SocialPerson Person(string id) => new() { UserId = id, Login = id[Id.Length..], DisplayName = id[Id.Length..] };

    internal static PlayerPresence? Presence(string userId) => userId switch
    {
        Id + "Kaiser" => new("in_room", "DEMO86K1"),
        Id + "Aluclown" or Id + "ElGranCapitanDeLosTerciosDeFlandes" => new("in_game", "DEMO86R1"),
        Id + "Malinche" or Id + "Cuzco" or Id + "Rioplatense" => new("idle", null),
        _ => null,
    };

    /// <summary>Where everybody is in a variant.</summary>
    internal static Func<string, PlayerPresence?> PresenceIn(string variant) => id => PreviewSocialPlay.Moves(variant, id, out var at) ? at : Presence(id);

    /// <summary>Whom each variant opens on; null = nobody chosen yet.</summary>
    internal static SocialPerson? Opens(string variant) => variant switch
    {
        "d" or "f" or "k" or "l" or "m" => null,
        "b" => Person(Id + "ElGranCapitanDeLosTerciosDeFlandes"),
        "j" => Person(Id + "Cuzco"),
        "h" => Person(Id + "Bicorne"),
        _ when PreviewSocialPlay.Has(variant) => PreviewSocialPlay.Opens(variant) is { } name ? Person(Id + name) : null,
        _ => Person(Id + "Kaiser"),
    };

    private List<SocialPerson> Are(string state) => _state.Where(s => s.Value == state).Select(s => Person(s.Key)).ToList();

    private IEnumerable<DirectMessage> With(string userId) => _messages.Where(m => m.FromId == userId || m.ToId == userId);

    public Task<SocialResponse> GetSocialAsync(CancellationToken ct = default)
    {
        if (_variant == "f") throw new LobbyApiException(500, "internal", "Preview.", null);
        return Task.FromResult(new SocialResponse
        {
            Settings = _settings,
            Friends = Are("friends"),
            Incoming = Are("incoming"),
            Outgoing = Are("outgoing"),
            Blocked = _blocked.Select(Person).ToList(),
            Conversations = _messages.Select(m => m.FromId == Me ? m.ToId : m.FromId).Distinct().Select(id =>
            {
                var last = With(id).Last();
                var p = Person(id);
                return new MessageConversation
                {
                    UserId = id, Login = p.Login, DisplayName = p.DisplayName, LastId = last.Id, LastFrom = last.FromId,
                    LastBody = last.Body, LastAt = last.CreatedAt,
                    Unread = With(id).Count(m => m.FromId == id && m.Id > _readUpTo.GetValueOrDefault(id)),
                };
            }).ToList(),
        });
    }

    public Task<SocialSettings> SaveSocialAsync(SocialSettings change, CancellationToken ct = default)
    {
        _settings.MessagesFrom = change.MessagesFrom ?? _settings.MessagesFrom;
        _settings.InvitesFrom = change.InvitesFrom ?? _settings.InvitesFrom;
        _settings.AppearOffline = change.AppearOffline ?? _settings.AppearOffline;
        return Task.FromResult(_settings);
    }

    public Task<FriendResponse> AddFriendAsync(string userId, CancellationToken ct = default)
        => Task.FromResult(new FriendResponse { State = _state[userId] = _state.GetValueOrDefault(userId) == "incoming" ? "friends" : "outgoing" });

    public Task<FriendResponse> RemoveFriendAsync(string userId, CancellationToken ct = default)
    {
        _state.Remove(userId);
        return Task.FromResult(new FriendResponse { State = "none" });
    }

    public Task<MessagePageResponse> GetMessagesWithAsync(string userId, long? before = null, CancellationToken ct = default)
        => Task.FromResult(new MessagePageResponse
        {
            User = Person(userId),
            Messages = With(userId).Where(m => before == null || m.Id < before).ToList(),
            CanReply = true,
        });

    private MessageReply? QuoteOf(long? id)
        => _messages.FirstOrDefault(m => m.Id == id) is { } said ? new MessageReply { Id = said.Id, FromId = said.FromId, Body = said.Body } : null;

    public Task<SendMessageResponse> SendMessageAsync(string userId, string body, long? replyTo = null, CancellationToken ct = default)
    {
        if (_variant == "g") throw new LobbyApiException(403, "dm_refused", "Preview.", null);
        var message = new DirectMessage
        {
            Id = _messages.Count + 1, FromId = Me, ToId = userId, Body = body, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Reply = QuoteOf(replyTo),
        };
        _messages.Add(message);
        return Task.FromResult(new SendMessageResponse { Message = message });
    }

    public Task<ReadMessagesResponse> ReadMessagesAsync(string userId, long upTo, CancellationToken ct = default)
    {
        _readUpTo[userId] = upTo;
        return Task.FromResult(new ReadMessagesResponse());
    }

    public Task<BlockResponse> BlockAsync(string userId, CancellationToken ct = default)
    {
        _blocked.Add(userId);
        _state.Remove(userId);
        return Task.FromResult(new BlockResponse { Blocked = true });
    }

    public Task<BlockResponse> UnblockAsync(string userId, CancellationToken ct = default)
    {
        _blocked.Remove(userId);
        return Task.FromResult(new BlockResponse());
    }
}
