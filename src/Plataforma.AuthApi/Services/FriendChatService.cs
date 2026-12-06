using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Persists direct chat messages and enforces the friendship boundary.
/// </summary>
public sealed class FriendChatService(
    PlatformDbContext dbContext,
    TimeProvider timeProvider,
    IPlayerPresenceTracker presenceTracker) : IFriendChatService
{
    private const int MaximumMessageLength = 2000;
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(3);

    public async Task<bool> CanChatAsync(
        Guid userId,
        Guid friendUserId,
        CancellationToken cancellationToken)
    {
        if (userId == friendUserId)
        {
            return false;
        }

        var (lowerUserId, upperUserId) = OrderIds(userId, friendUserId);
        var isFriend = await dbContext.FriendConnections
            .AsNoTracking()
            .AnyAsync(
                connection =>
                    connection.LowerUserId == lowerUserId &&
                    connection.UpperUserId == upperUserId &&
                    connection.Status == FriendConnectionStatus.Accepted,
                cancellationToken);
        if (!isFriend)
        {
            return false;
        }

        return !await dbContext.UserBlocks
            .AsNoTracking()
            .AnyAsync(
                block =>
                    (block.BlockerUserId == userId && block.BlockedUserId == friendUserId) ||
                    (block.BlockerUserId == friendUserId && block.BlockedUserId == userId),
                cancellationToken);
    }

    public async Task<ChatHistoryResponse?> GetHistoryAsync(
        Guid userId,
        Guid friendUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!await CanChatAsync(userId, friendUserId, cancellationToken))
        {
            return null;
        }

        var messages = await dbContext.FriendMessages
            .AsNoTracking()
            .Where(message =>
                (message.SenderUserId == userId && message.RecipientUserId == friendUserId) ||
                (message.SenderUserId == friendUserId && message.RecipientUserId == userId))
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = messages.Count > pageSize;
        var pageMessages = messages
            .Take(pageSize)
            .Reverse()
            .Select(ToResponse)
            .ToArray();

        return new ChatHistoryResponse(pageMessages, page, pageSize, hasMore);
    }

    public async Task<SendChatMessageResult> SendMessageAsync(
        Guid userId,
        Guid friendUserId,
        string? content,
        CancellationToken cancellationToken)
    {
        var messageContent = content?.Trim();
        if (string.IsNullOrEmpty(messageContent) || messageContent.Length > MaximumMessageLength)
        {
            return new SendChatMessageResult(SendChatMessageStatus.InvalidContent, null);
        }

        if (!await CanChatAsync(userId, friendUserId, cancellationToken))
        {
            return new SendChatMessageResult(SendChatMessageStatus.NotFriends, null);
        }

        // A message resent by a flaky connection or a double Enter arrives with the same text within seconds:
        // hand back the one already stored instead of showing it twice.
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var repeatSince = nowUtc - RepeatWindow;
        var repeated = await dbContext.FriendMessages
            .AsNoTracking()
            .Where(entry =>
                entry.SenderUserId == userId &&
                entry.RecipientUserId == friendUserId &&
                entry.CreatedAtUtc > repeatSince)
            .OrderByDescending(entry => entry.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (repeated is not null && repeated.Content == messageContent)
        {
            return new SendChatMessageResult(SendChatMessageStatus.Sent, ToResponse(repeated), IsRepeat: true);
        }

        var message = new FriendMessage
        {
            SenderUserId = userId,
            RecipientUserId = friendUserId,
            Content = messageContent,
            CreatedAtUtc = nowUtc
        };
        dbContext.FriendMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SendChatMessageResult(SendChatMessageStatus.Sent, ToResponse(message));
    }

    public async Task<IReadOnlyList<ChatConversationSummaryResponse>> GetConversationsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var friendIds = await dbContext.FriendConnections
            .AsNoTracking()
            .Where(connection =>
                connection.Status == FriendConnectionStatus.Accepted &&
                (connection.LowerUserId == userId || connection.UpperUserId == userId))
            .Select(connection => connection.LowerUserId == userId
                ? connection.UpperUserId
                : connection.LowerUserId)
            .ToListAsync(cancellationToken);

        if (friendIds.Count == 0)
        {
            return [];
        }

        var usersById = await dbContext.Users
            .AsNoTracking()
            .Where(user => friendIds.Contains(user.Id) && user.DeactivatedAtUtc == null)
            .Select(user => new { user.Id, user.PlayerName, user.ProfileIconId })
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        // Aggregate in the database: the history can hold years of messages, the list needs one per friend.
        var lastSentAt = await dbContext.FriendMessages
            .AsNoTracking()
            .Where(message => message.SenderUserId == userId && friendIds.Contains(message.RecipientUserId))
            .GroupBy(message => message.RecipientUserId)
            .Select(group => new { FriendId = group.Key, LastAt = group.Max(message => message.CreatedAtUtc) })
            .ToListAsync(cancellationToken);
        var lastReceivedAt = await dbContext.FriendMessages
            .AsNoTracking()
            .Where(message => message.RecipientUserId == userId && friendIds.Contains(message.SenderUserId))
            .GroupBy(message => message.SenderUserId)
            .Select(group => new { FriendId = group.Key, LastAt = group.Max(message => message.CreatedAtUtc) })
            .ToListAsync(cancellationToken);
        var lastAtByFriend = lastSentAt.Concat(lastReceivedAt)
            .GroupBy(entry => entry.FriendId)
            .ToDictionary(group => group.Key, group => group.Max(entry => entry.LastAt));

        var lastByFriend = new Dictionary<Guid, FriendMessage>();
        if (lastAtByFriend.Count > 0)
        {
            var lastTimes = lastAtByFriend.Values.Distinct().ToArray();
            var candidates = await dbContext.FriendMessages
                .AsNoTracking()
                .Where(message =>
                    ((message.SenderUserId == userId && friendIds.Contains(message.RecipientUserId)) ||
                     (message.RecipientUserId == userId && friendIds.Contains(message.SenderUserId))) &&
                    lastTimes.Contains(message.CreatedAtUtc))
                .ToListAsync(cancellationToken);
            foreach (var message in candidates.OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id))
            {
                var friendId = message.SenderUserId == userId ? message.RecipientUserId : message.SenderUserId;
                if (lastAtByFriend.TryGetValue(friendId, out var lastAt) && message.CreatedAtUtc == lastAt)
                {
                    lastByFriend.TryAdd(friendId, message);
                }
            }
        }

        var unreadByFriend = await dbContext.FriendMessages
            .AsNoTracking()
            .Where(message =>
                message.RecipientUserId == userId &&
                message.ReadAtUtc == null &&
                friendIds.Contains(message.SenderUserId))
            .GroupBy(message => message.SenderUserId)
            .Select(group => new { FriendId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.FriendId, entry => entry.Count, cancellationToken);

        var onlineUsers = presenceTracker.GetOnlineUsers(friendIds);

        return usersById.Values
            .Select(friend =>
            {
                lastByFriend.TryGetValue(friend.Id, out var lastMessage);
                return new ChatConversationSummaryResponse(
                    friend.Id,
                    friend.PlayerName ?? string.Empty,
                    friend.ProfileIconId,
                    onlineUsers.Contains(friend.Id),
                    lastMessage?.Content,
                    lastMessage?.SenderUserId,
                    lastMessage is null
                        ? null
                        : new DateTimeOffset(DateTime.SpecifyKind(lastMessage.CreatedAtUtc, DateTimeKind.Utc)),
                    unreadByFriend.GetValueOrDefault(friend.Id));
            })
            .OrderByDescending(summary => summary.LastMessageAtUtc ?? DateTimeOffset.MinValue)
            .ThenBy(summary => summary.PlayerName)
            .ToArray();
    }

    public async Task<int> MarkAsReadAsync(
        Guid userId,
        Guid friendUserId,
        CancellationToken cancellationToken)
    {
        if (!await CanChatAsync(userId, friendUserId, cancellationToken))
        {
            return 0;
        }

        var readAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        return await dbContext.FriendMessages
            .Where(message =>
                message.SenderUserId == friendUserId &&
                message.RecipientUserId == userId &&
                message.ReadAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(message => message.ReadAtUtc, readAtUtc),
                cancellationToken);
    }

    private static ChatMessageResponse ToResponse(FriendMessage message) =>
        new(
            message.Id,
            message.SenderUserId,
            message.RecipientUserId,
            message.Content,
            new DateTimeOffset(DateTime.SpecifyKind(message.CreatedAtUtc, DateTimeKind.Utc)),
            message.ReadAtUtc.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(message.ReadAtUtc.Value, DateTimeKind.Utc))
                : null);

    private static (Guid Lower, Guid Upper) OrderIds(Guid first, Guid second) =>
        first.CompareTo(second) < 0 ? (first, second) : (second, first);
}
