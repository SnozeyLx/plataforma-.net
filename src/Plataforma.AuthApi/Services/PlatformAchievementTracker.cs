using Microsoft.EntityFrameworkCore;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Awards platform-wide milestone achievements and increments player platform XP.
/// Progress, completion and XP are changed with conditional single-statement updates, so parallel calls
/// (two friend requests accepted at once, a double-clicked checkout) neither lose increments nor award twice.
/// Call it after the caller's own changes are saved: it never fails the caller's operation.
/// </summary>
internal static class PlatformAchievementTracker
{
    public static async Task TryIncrementAsync(
        PlatformDbContext dbContext,
        Guid userId,
        string achievementCode,
        long incrementBy,
        DateTime utcNow,
        CancellationToken cancellationToken) =>
        await IncrementAsync(dbContext, userId, achievementCode, incrementBy, utcNow, retryOnCreateRace: true, cancellationToken);

    private static async Task IncrementAsync(
        PlatformDbContext dbContext,
        Guid userId,
        string achievementCode,
        long incrementBy,
        DateTime utcNow,
        bool retryOnCreateRace,
        CancellationToken cancellationToken)
    {
        if (incrementBy <= 0)
        {
            return;
        }

        var definition = await dbContext.PlatformAchievements
            .AsNoTracking()
            .Where(entry => entry.Code == achievementCode && entry.Status == AchievementStatus.Active)
            .Select(entry => new { entry.Id, entry.TargetProgress, entry.Points })
            .SingleOrDefaultAsync(cancellationToken);
        if (definition is null)
        {
            return;
        }

        var target = definition.TargetProgress;
        var progress = dbContext.UserPlatformAchievements
            .Where(entry => entry.UserId == userId && entry.PlatformAchievementId == definition.Id);

        var incremented = await progress
            .Where(entry => entry.CompletedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        entry => entry.ProgressCurrent,
                        entry => entry.ProgressCurrent + incrementBy >= target ? target : entry.ProgressCurrent + incrementBy)
                    .SetProperty(entry => entry.UpdatedAtUtc, utcNow),
                cancellationToken);
        if (incremented == 0)
        {
            if (await progress.AnyAsync(cancellationToken))
            {
                return; // already completed
            }

            if (!await TryCreateProgressAsync(dbContext, userId, definition.Id, Math.Min(target, incrementBy), utcNow, cancellationToken))
            {
                // A parallel call created the row first: add on top of it (once; any other failure just skips).
                if (retryOnCreateRace)
                {
                    await IncrementAsync(dbContext, userId, achievementCode, incrementBy, utcNow, retryOnCreateRace: false, cancellationToken);
                }

                return;
            }
        }

        // Exactly one caller flips CompletedAtUtc, and only that caller awards the XP.
        var completed = await progress
            .Where(entry => entry.CompletedAtUtc == null && entry.ProgressCurrent >= target)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.CompletedAtUtc, utcNow), cancellationToken);
        if (completed == 0 || definition.Points == 0)
        {
            return;
        }

        var users = dbContext.Users.Where(user => user.Id == userId);
        await users.ExecuteUpdateAsync(
            setters => setters.SetProperty(user => user.PlatformExperience, user => user.PlatformExperience + definition.Points),
            cancellationToken);
        var experience = await users.Select(user => user.PlatformExperience).FirstOrDefaultAsync(cancellationToken);
        var level = Math.Max(1, (int)(experience / 100) + 1);
        // Levels only go up, so a slower parallel award cannot write an older, lower level over a newer one.
        await users
            .Where(user => user.PlatformLevel < level)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.PlatformLevel, level), cancellationToken);
    }

    private static async Task<bool> TryCreateProgressAsync(
        PlatformDbContext dbContext,
        Guid userId,
        Guid achievementId,
        long progressCurrent,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var row = new UserPlatformAchievement
        {
            UserId = userId,
            PlatformAchievementId = achievementId,
            ProgressCurrent = progressCurrent,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };
        dbContext.UserPlatformAchievements.Add(row);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
        finally
        {
            dbContext.Entry(row).State = EntityState.Detached;
        }
    }
}
