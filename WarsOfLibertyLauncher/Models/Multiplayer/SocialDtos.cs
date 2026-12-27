using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace WarsOfLibertyLauncher.Models.Multiplayer;

/// <summary>A person as the friends and message routes send him.</summary>
public class SocialPerson
{
    [JsonPropertyName("user_id")] public string UserId { get; set; } = "";
    [JsonPropertyName("login")] public string? Login { get; set; }
    [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    [JsonPropertyName("avatar_url")] public string? AvatarUrl { get; set; }
}

/// <summary>One private message. <c>created_at</c> is epoch milliseconds.</summary>
public class DirectMessage
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("from_id")] public string FromId { get; set; } = "";
    [JsonPropertyName("to_id")] public string ToId { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("created_at")] public long CreatedAt { get; set; }
    /// <summary>The message it answers, while the server keeps that one.</summary>
    [JsonPropertyName("reply")] public MessageReply? Reply { get; set; }
}

public class MessageReply
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("from_id")] public string FromId { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

/// <summary>One line of the list: the other person and the last thing said.</summary>
public class MessageConversation : SocialPerson
{
    [JsonPropertyName("last_id")] public long LastId { get; set; }
    [JsonPropertyName("last_from")] public string? LastFrom { get; set; }
    [JsonPropertyName("last_body")] public string? LastBody { get; set; }
    [JsonPropertyName("last_at")] public long LastAt { get; set; }
    [JsonPropertyName("unread")] public int Unread { get; set; }
}

/// <summary>Who may reach the player, and whether they are seen. <c>all</c>, <c>friends</c> or
/// <c>none</c>; a null part of a request is left as it is.</summary>
public class SocialSettings
{
    public const string All = "all";
    public const string Friends = "friends";
    public const string None = "none";

    [JsonPropertyName("messages_from")] public string? MessagesFrom { get; set; }
    [JsonPropertyName("invites_from")] public string? InvitesFrom { get; set; }
    [JsonPropertyName("appear_offline")] public bool? AppearOffline { get; set; }
}

/// <summary><c>GET /social</c>: everything the window lists, in one answer.</summary>
public class SocialResponse
{
    [JsonPropertyName("friends")] public List<SocialPerson>? Friends { get; set; }
    [JsonPropertyName("incoming")] public List<SocialPerson>? Incoming { get; set; }
    [JsonPropertyName("outgoing")] public List<SocialPerson>? Outgoing { get; set; }
    [JsonPropertyName("blocked")] public List<SocialPerson>? Blocked { get; set; }
    [JsonPropertyName("conversations")] public List<MessageConversation>? Conversations { get; set; }
    [JsonPropertyName("settings")] public SocialSettings? Settings { get; set; }
}

/// <summary><c>POST</c> and <c>DELETE /friends/:userId</c>: what the two are now, seen by the caller:
/// <c>friends</c>, <c>outgoing</c>, <c>incoming</c> or <c>none</c>.</summary>
public class FriendResponse
{
    [JsonPropertyName("state")] public string? State { get; set; }
}

/// <summary>The live <c>friend_update</c> frame, seen by whoever receives it.</summary>
public class FriendUpdateFrame
{
    [JsonPropertyName("user")] public SocialPerson? User { get; set; }
    [JsonPropertyName("state")] public string? State { get; set; }
}

/// <summary><c>GET /messages/:userId</c>: one page, oldest first.</summary>
public class MessagePageResponse
{
    [JsonPropertyName("user")] public SocialPerson? User { get; set; }
    [JsonPropertyName("messages")] public List<DirectMessage>? Messages { get; set; }
    [JsonPropertyName("more")] public bool More { get; set; }
    /// <summary>The server takes <see cref="SendMessageRequest.ReplyTo"/>. Absent from an older one.</summary>
    [JsonPropertyName("can_reply")] public bool? CanReply { get; set; }
}

/// <summary><c>POST /messages/:userId</c>.</summary>
public class SendMessageRequest
{
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("reply_to")] public long? ReplyTo { get; set; }
}

public class SendMessageResponse
{
    [JsonPropertyName("message")] public DirectMessage? Message { get; set; }
}

/// <summary><c>POST /messages/:userId/read</c>.</summary>
public class ReadMessagesRequest
{
    [JsonPropertyName("up_to")] public long UpTo { get; set; }
}

public class ReadMessagesResponse
{
    [JsonPropertyName("read")] public int Read { get; set; }
}

/// <summary><c>POST</c> and <c>DELETE /blocks/:userId</c>.</summary>
public class BlockResponse
{
    [JsonPropertyName("blocked")] public bool Blocked { get; set; }
}

/// <summary>The live <c>direct_message</c> frame.</summary>
public class DirectMessageFrame
{
    [JsonPropertyName("message")] public DirectMessage? Message { get; set; }
    [JsonPropertyName("from")] public SocialPerson? From { get; set; }
}
