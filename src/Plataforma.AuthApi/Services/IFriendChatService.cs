using Plataforma.AuthApi.Contracts;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Reads and sends messages between confirmed friends.
/// </summary>
public interface IFriendChatService
{
    Task<bool> CanChatAsync(
        Guid userId,
        Guid friendUserId,
        CancellationToken cancellationToken);

    Task<ChatHistoryResponse?> GetHistoryAsync(
        Guid userId,
        Guid friendUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<SendChatMessageResult> SendMessageAsync(
        Guid userId,
        Guid friendUserId,
        string? content,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatConversationSummaryResponse>> GetConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<int> MarkAsReadAsync(
        Guid userId,
        Guid friendUserId,
        CancellationToken cancellationToken);
}

public enum SendChatMessageStatus
{
    Sent,
    NotFriends,
    InvalidContent
}

/// <param name="IsRepeat">The same text was just sent to the same friend; <paramref name="Message"/> is that earlier message.</param>
public sealed record SendChatMessageResult(
    SendChatMessageStatus Status,
    ChatMessageResponse? Message,
    bool IsRepeat = false);
