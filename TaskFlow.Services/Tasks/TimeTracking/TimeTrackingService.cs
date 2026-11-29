using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Services.Projects;
using AsyncTask = System.Threading.Tasks.Task;

namespace TaskFlow.Services.Tasks.TimeTracking;

public sealed class TimeTrackingService : ITimeTrackingService
{
    private const int MaxMinutes = 1440;
    private const int MaxDescriptionLength = 1000;
    private static readonly TimeSpan MaxTimerAge = TimeSpan.FromHours(12);

    private const string ArchivedMessage =
        "This task is archived, so it is read only.";

    private readonly ApplicationDbContext _dbContext;
    private readonly TimeProvider _clock;

    public TimeTrackingService(ApplicationDbContext dbContext, TimeProvider clock)
    {
        _dbContext = dbContext;
        _clock = clock;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    // ---------------------------------------------------------
    // Permissions (built on ProjectAccess)
    // ---------------------------------------------------------

    private readonly record struct ProjectPermissions(
        bool CanRead, bool CanWrite, bool CanManage);

    private async Task<ProjectPermissions> GetPermissionsAsync(
        Guid projectId, string userId)
    {
        if (await _dbContext.Projects.ManageableBy(userId)
                .AnyAsync(p => p.Id == projectId))
            return new(true, true, true);

        if (await _dbContext.Projects.WritableBy(userId)
                .AnyAsync(p => p.Id == projectId))
            return new(true, true, false);

        var canRead = await _dbContext.Projects.ReadableBy(userId)
            .AnyAsync(p => p.Id == projectId);

        return new(canRead, false, false);
    }

    private sealed record TaskInfo(
        Guid ProjectId, string Title, bool IsArchived, int? EstimatedMinutes);

    private async Task<(TaskInfo? Info, ProjectPermissions Perms)> LoadAsync(
        Guid taskId, string userId)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return (null, default);

        var info = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && !t.BoardColumn.Board.IsArchived)
            .Select(t => new TaskInfo(
                t.BoardColumn.Board.ProjectId,
                t.Title,
                t.IsArchived,
                t.EstimatedMinutes))
            .SingleOrDefaultAsync();

        if (info is null) return (null, default);

        var perms = await GetPermissionsAsync(info.ProjectId, userId);
        return perms.CanRead ? (info, perms) : (null, default);
    }

    // ---------------------------------------------------------
    // Timer maths
    // ---------------------------------------------------------

    // Worked time: until now (or until the pause), minus earlier pauses,
    // never more than 12 hours.
    private int WorkedSeconds(TaskTimer t)
    {
        var end = t.IsRunning ? Now : (t.PausedAt ?? Now);
        var seconds = (end - t.StartedAt).TotalSeconds - t.TotalPausedSeconds;

        if (seconds < 0) seconds = 0;
        var cap = MaxTimerAge.TotalSeconds;
        return (int)Math.Min(seconds, cap);
    }

    private bool IsTooOld(TaskTimer t) => Now - t.StartedAt > MaxTimerAge;

    // Saves the worked time as an entry (if it reaches a minute) and
    // deactivates the timer. Does not call SaveChanges.
    private bool CloseTimer(TaskTimer timer)
    {
        var minutes = WorkedSeconds(timer) / 60;
        var saved = false;

        if (minutes >= 1)
        {
            var end = timer.IsRunning ? Now : (timer.PausedAt ?? Now);
            if (end - timer.StartedAt > MaxTimerAge)
                end = timer.StartedAt + MaxTimerAge;

            _dbContext.TimeEntries.Add(new TimeEntry
            {
                Id = Guid.NewGuid(),
                TaskId = timer.TaskId,
                UserId = timer.UserId,
                StartTime = timer.StartedAt,
                EndTime = end,
                DurationMinutes = minutes,
                CreatedAt = Now
            });
            saved = true;
        }

        timer.IsActive = false;
        timer.IsRunning = false;
        timer.UpdatedAt = Now;
        return saved;
    }

    // Stops the user's active timer when it was left running too long.
    private async Task<TaskTimer?> LoadActiveTimerAsync(string userId)
    {
        var timer = await _dbContext.TaskTimers
            .SingleOrDefaultAsync(t => t.UserId == userId && t.IsActive);

        if (timer is not null && IsTooOld(timer))
        {
            CloseTimer(timer);
            await _dbContext.SaveChangesAsync();
            return null;
        }

        return timer;
    }

    // ---------------------------------------------------------
    // Read
    // ---------------------------------------------------------

    public async Task<TaskTimeDetails?> GetTaskTimeAsync(Guid taskId, string userId)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return null;

        // Close a stale timer before reading totals.
        await LoadActiveTimerAsync(userId);

        var rows = await _dbContext.TimeEntries
            .AsNoTracking()
            .Where(e => e.TaskId == taskId)
            .OrderByDescending(e => e.StartTime)
            .Select(e => new
            {
                e.Id,
                e.UserId,
                Name = e.User.FirstName + " " + e.User.LastName,
                e.StartTime,
                e.DurationMinutes,
                e.Description
            })
            .ToListAsync();

        var canWrite = perms.CanWrite && !info.IsArchived;

        var entries = rows.Select(e => new TimeEntryView
        {
            Id = e.Id,
            UserId = e.UserId,
            UserName = e.Name,
            StartTime = e.StartTime,
            DurationMinutes = e.DurationMinutes,
            Description = e.Description,
            CanEdit = canWrite && e.UserId == userId,
            CanDelete = !info.IsArchived &&
                ((perms.CanWrite && e.UserId == userId) || perms.CanManage)
        }).ToList();

        var logged = entries.Sum(e => e.DurationMinutes);

        var details = new TaskTimeDetails
        {
            TaskId = taskId,
            Entries = entries,
            LoggedMinutes = logged,
            EstimatedMinutes = info.EstimatedMinutes,
            CanTrack = canWrite
        };

        if (info.EstimatedMinutes is > 0)
        {
            var est = info.EstimatedMinutes.Value;
            details.RemainingMinutes = Math.Max(0, est - logged);
            details.OverEstimate = logged > est;
            details.Percent = (int)Math.Min(100, Math.Round(logged * 100.0 / est));
        }

        details.MyTimer = await GetMyActiveTimerAsync(userId);
        details.MyTimerIsOnThisTask = details.MyTimer?.TaskId == taskId;

        return details;
    }

    public async Task<ActiveTimerView?> GetMyActiveTimerAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;

        var timer = await LoadActiveTimerAsync(userId);
        if (timer is null) return null;

        var title = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.Id == timer.TaskId)
            .Select(t => t.Title)
            .SingleOrDefaultAsync() ?? string.Empty;

        return new ActiveTimerView
        {
            TimerId = timer.Id,
            TaskId = timer.TaskId,
            TaskTitle = title,
            StartedAt = timer.StartedAt,
            IsRunning = timer.IsRunning,
            ElapsedSeconds = WorkedSeconds(timer)
        };
    }

    // ---------------------------------------------------------
    // Start
    // ---------------------------------------------------------

    public async Task<TimeResult> StartTimerAsync(Guid taskId, string userId)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return TimeResult.NotFound();

        if (!perms.CanWrite)
            return TimeResult.Forbidden(
                "You have view-only access to this project, so you cannot track time.");

        if (info.IsArchived)
            return TimeResult.Forbidden(ArchivedMessage);

        var ownsTransaction = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction
            ? await _dbContext.Database.BeginTransactionAsync()
            : null;

        try
        {
            string? notice = null;

            var existing = await LoadActiveTimerAsync(userId);

            if (existing is not null)
            {
                if (existing.TaskId == taskId)
                    return TimeResult.Invalid("A timer is already running on this task.");

                var oldTitle = await _dbContext.Tasks
                    .Where(t => t.Id == existing.TaskId)
                    .Select(t => t.Title)
                    .SingleOrDefaultAsync();

                var saved = CloseTimer(existing);

                // The old timer must be inactive before the new one is added,
                // because only one active timer per person is allowed.
                await _dbContext.SaveChangesAsync();

                notice = saved
                    ? $"Your timer on \"{oldTitle}\" was stopped and saved."
                    : $"Your timer on \"{oldTitle}\" was stopped (under a minute, not saved).";
            }

            _dbContext.TaskTimers.Add(new TaskTimer
            {
                Id = Guid.NewGuid(),
                TaskId = taskId,
                UserId = userId,
                StartedAt = Now,
                IsRunning = true,
                IsActive = true,
                CreatedAt = Now
            });

            await _dbContext.SaveChangesAsync();

            if (tx is not null) await tx.CommitAsync();
            return TimeResult.Success(notice);
        }
        catch (DbUpdateException)
        {
            return TimeResult.Failed(
                "The timer could not be started. Please try again.");
        }
    }

    // ---------------------------------------------------------
    // Pause / resume / stop
    // ---------------------------------------------------------

    private async Task<(TaskTimer? Timer, TimeResult? Error)> LoadMyTimerAsync(
        Guid taskId, string userId, bool requireWrite)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return (null, TimeResult.NotFound());

        if (requireWrite && !perms.CanWrite)
            return (null, TimeResult.Forbidden(
                "You have view-only access to this project, so you cannot track time."));

        var timer = await LoadActiveTimerAsync(userId);

        if (timer is null || timer.TaskId != taskId)
            return (null, TimeResult.Invalid("You have no active timer on this task."));

        return (timer, null);
    }

    public async Task<TimeResult> PauseTimerAsync(Guid taskId, string userId)
    {
        var (timer, error) = await LoadMyTimerAsync(taskId, userId, true);
        if (error is not null) return error;

        if (!timer!.IsRunning)
            return TimeResult.Invalid("The timer is already paused.");

        timer.IsRunning = false;
        timer.PausedAt = Now;
        timer.UpdatedAt = Now;

        return await SaveAsync("The timer could not be paused. Please try again.");
    }

    public async Task<TimeResult> ResumeTimerAsync(Guid taskId, string userId)
    {
        var (timer, error) = await LoadMyTimerAsync(taskId, userId, true);
        if (error is not null) return error;

        if (timer!.IsRunning)
            return TimeResult.Invalid("The timer is already running.");

        if (timer.PausedAt is not null)
        {
            timer.TotalPausedSeconds +=
                (int)Math.Max(0, (Now - timer.PausedAt.Value).TotalSeconds);
        }

        timer.PausedAt = null;
        timer.IsRunning = true;
        timer.UpdatedAt = Now;

        return await SaveAsync("The timer could not be resumed. Please try again.");
    }

    public async Task<TimeResult> StopTimerAsync(Guid taskId, string userId)
    {
        var (timer, error) = await LoadMyTimerAsync(taskId, userId, true);
        if (error is not null) return error;

        var saved = CloseTimer(timer!);

        var result = await SaveAsync("The timer could not be stopped. Please try again.");

        if (result.Succeeded && !saved)
            result.Notice = "The timer ran for less than a minute, so no time was saved.";

        return result;
    }

    // ---------------------------------------------------------
    // Manual entries
    // ---------------------------------------------------------

    public async Task<TimeResult> AddEntryAsync(
        Guid taskId, string userId,
        DateTime date, int durationMinutes, string? description)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return TimeResult.NotFound();

        if (!perms.CanWrite)
            return TimeResult.Forbidden(
                "You have view-only access to this project, so you cannot log time.");

        if (info.IsArchived)
            return TimeResult.Forbidden(ArchivedMessage);

        var error = ValidateEntry(date, durationMinutes, description,
            out var normalized);
        if (error is not null) return TimeResult.Invalid(error);

        var start = date.Date;

        _dbContext.TimeEntries.Add(new TimeEntry
        {
            Id = Guid.NewGuid(),
            TaskId = taskId,
            UserId = userId,
            Description = normalized,
            StartTime = start,
            EndTime = start.AddMinutes(durationMinutes),
            DurationMinutes = durationMinutes,
            CreatedAt = Now
        });

        return await SaveAsync("The time could not be saved. Please try again.");
    }

    public async Task<TimeResult> UpdateEntryAsync(
        Guid taskId, Guid entryId, string userId,
        DateTime date, int durationMinutes, string? description)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return TimeResult.NotFound();

        var entry = await _dbContext.TimeEntries
            .SingleOrDefaultAsync(e => e.Id == entryId && e.TaskId == taskId);

        if (entry is null) return TimeResult.NotFound();

        if (entry.UserId != userId)
            return TimeResult.Forbidden("You can only edit your own time entries.");

        if (!perms.CanWrite)
            return TimeResult.Forbidden(
                "You have view-only access to this project, so you cannot edit time.");

        if (info.IsArchived)
            return TimeResult.Forbidden(ArchivedMessage);

        var error = ValidateEntry(date, durationMinutes, description,
            out var normalized);
        if (error is not null) return TimeResult.Invalid(error);

        entry.Description = normalized;
        entry.StartTime = date.Date;
        entry.EndTime = date.Date.AddMinutes(durationMinutes);
        entry.DurationMinutes = durationMinutes;

        return await SaveAsync("The time could not be saved. Please try again.");
    }

    public async Task<TimeResult> DeleteEntryAsync(
        Guid taskId, Guid entryId, string userId)
    {
        var (info, perms) = await LoadAsync(taskId, userId);
        if (info is null) return TimeResult.NotFound();

        var entry = await _dbContext.TimeEntries
            .SingleOrDefaultAsync(e => e.Id == entryId && e.TaskId == taskId);

        if (entry is null) return TimeResult.NotFound();

        var isAuthor = entry.UserId == userId;

        if (!perms.CanManage && !(isAuthor && perms.CanWrite))
            return TimeResult.Forbidden(
                "You do not have permission to delete this time entry.");

        if (info.IsArchived)
            return TimeResult.Forbidden(ArchivedMessage);

        _dbContext.TimeEntries.Remove(entry);

        return await SaveAsync("The time entry could not be deleted. Please try again.");
    }

    // ---------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------

    private string? ValidateEntry(
        DateTime date, int minutes, string? description, out string? normalized)
    {
        normalized = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        if (minutes < 1 || minutes > MaxMinutes)
            return "The duration must be between 1 and 1440 minutes.";

        if (normalized?.Length > MaxDescriptionLength)
            return "The description cannot exceed 1000 characters.";

        if (date.Date > Now.Date)
            return "The date cannot be in the future.";

        return null;
    }

    private async Task<TimeResult> SaveAsync(string failureMessage)
    {
        try
        {
            await _dbContext.SaveChangesAsync();
            return TimeResult.Success();
        }
        catch (DbUpdateException)
        {
            return TimeResult.Failed(failureMessage);
        }
    }
}