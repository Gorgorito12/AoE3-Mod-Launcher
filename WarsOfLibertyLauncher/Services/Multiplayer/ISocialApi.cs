using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the friends and the private messages ask of the server, so the preview and the
/// tests can answer it without one.</summary>
internal interface ISocialApi
{
    Task<SocialResponse> GetSocialAsync(CancellationToken ct = default);
    Task<SocialSettings> SaveSocialAsync(SocialSettings change, CancellationToken ct = default);

    /// <summary>Asks for the friendship, or accepts it when the other one had asked.</summary>
    Task<FriendResponse> AddFriendAsync(string userId, CancellationToken ct = default);

    /// <summary>Declines, takes back or ends it, whichever there is.</summary>
    Task<FriendResponse> RemoveFriendAsync(string userId, CancellationToken ct = default);

    Task<MessagePageResponse> GetMessagesWithAsync(string userId, long? before = null, CancellationToken ct = default);
    Task<SendMessageResponse> SendMessageAsync(string userId, string body, long? replyTo = null, CancellationToken ct = default);
    Task<ReadMessagesResponse> ReadMessagesAsync(string userId, long upTo, CancellationToken ct = default);
    Task<BlockResponse> BlockAsync(string userId, CancellationToken ct = default);
    Task<BlockResponse> UnblockAsync(string userId, CancellationToken ct = default);
}
