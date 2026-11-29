namespace Plataforma.AuthApi.Contracts;

/// <summary>
/// A text message in a direct conversation between friends.
/// </summary>
public sealed record ChatMessageResponse(
    Guid MessageId,
    Guid SenderUserId,
    Guid RecipientUserId,
    string Content,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc = null);

/// <summary>
/// A page of messages from a direct conversation.
/// </summary>
public sealed record ChatHistoryResponse(
    IReadOnlyList<ChatMessageResponse> Messages,
    int Page,
    int PageSize,
    bool HasMore);

/// <summary>
/// Summary of a friend conversation shown in the expandable 1:1 chat sidebar.
/// </summary>
public sealed record ChatConversationSummaryResponse(
    Guid FriendUserId,
    string PlayerName,
    int ProfileIconId,
    bool IsOnline,
    string? LastMessageContent,
    Guid? LastMessageSenderUserId,
    DateTimeOffset? LastMessageAtUtc,
    int UnreadCount);
