using Microsoft.EntityFrameworkCore;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Awards platform-wide milestone achievements and increments player platform XP cleanly.
/// </summary>
internal static class PlatformAchievementTracker
{
    public static async Task TryIncrementAsync(
        PlatformDbContext dbContext,
        Guid userId,
        string achievementCode,
        long incrementBy,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var definition = await dbContext.PlatformAchievements
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entry => entry.Code == achievementCode && entry.Status == AchievementStatus.Active,
                cancellationToken);
        if (definition is null)
        {
            return;
        }

        var progress = await dbContext.UserPlatformAchievements
            .SingleOrDefaultAsync(
                entry => entry.UserId == userId && entry.PlatformAchievementId == definition.Id,
                cancellationToken);

        var alreadyCompleted = progress?.CompletedAtUtc is not null;
        if (progress is null)
        {
            progress = new UserPlatformAchievement
            {
                UserId = userId,
                PlatformAchievementId = definition.Id,
                ProgressCurrent = Math.Min(definition.TargetProgress, incrementBy),
                CreatedAtUtc = utcNow,
                UpdatedAtUtc = utcNow
            };
            dbContext.UserPlatformAchievements.Add(progress);
        }
        else if (!alreadyCompleted)
        {
            progress.ProgressCurrent = Math.Min(definition.TargetProgress, progress.ProgressCurrent + incrementBy);
            progress.UpdatedAtUtc = utcNow;
        }

        if (!alreadyCompleted && progress.ProgressCurrent >= definition.TargetProgress)
        {
            progress.CompletedAtUtc = utcNow;
            var user = await dbContext.Users.SingleOrDefaultAsync(entry => entry.Id == userId, cancellationToken);
            if (user is not null)
            {
                user.PlatformExperience += definition.Points;
                user.PlatformLevel = Math.Max(1, (int)(user.PlatformExperience / 100) + 1);
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Ignore concurrent achievement progress collisions cleanly.
        }
    }
}
