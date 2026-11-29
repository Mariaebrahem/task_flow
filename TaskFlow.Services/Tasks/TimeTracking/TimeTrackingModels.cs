using TaskFlow.Services.Tasks.Models;

namespace TaskFlow.Services.Tasks.TimeTracking;

public class TimeEntryView
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public DateTime StartTime { get; set; }
    public int DurationMinutes { get; set; }
    public string? Description { get; set; }
    public bool CanEdit { get; set; }
    public bool CanDelete { get; set; }
}

public class ActiveTimerView
{
    public Guid TimerId { get; set; }
    public Guid TaskId { get; set; }
    public string TaskTitle { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public bool IsRunning { get; set; }

    // Worked seconds so far (pauses excluded, capped at 12 hours).
    public int ElapsedSeconds { get; set; }
}

public class TaskTimeDetails
{
    public Guid TaskId { get; set; }
    public IReadOnlyList<TimeEntryView> Entries { get; set; }
        = Array.Empty<TimeEntryView>();

    public int LoggedMinutes { get; set; }
    public int? EstimatedMinutes { get; set; }

    // Null when there is no estimate.
    public int? RemainingMinutes { get; set; }
    public bool OverEstimate { get; set; }

    // 0-100 for the bar, null when there is no estimate.
    public int? Percent { get; set; }

    // The current user's active timer, on this or another task.
    public ActiveTimerView? MyTimer { get; set; }
    public bool MyTimerIsOnThisTask { get; set; }

    // Start/stop timers and add entries.
    public bool CanTrack { get; set; }
}

public class TimeResult
{
    public bool Succeeded { get; set; }
    public TaskFailureReason Reason { get; set; }
    public string? ErrorMessage { get; set; }

    // Extra info shown to the user, e.g. "Your timer on X was stopped and saved".
    public string? Notice { get; set; }

    public static TimeResult Success(string? notice = null) =>
        new() { Succeeded = true, Notice = notice };

    public static TimeResult NotFound() => new()
    {
        Reason = TaskFailureReason.NotFound,
        ErrorMessage = "The task could not be found."
    };

    public static TimeResult Forbidden(string message) => new()
    {
        Reason = TaskFailureReason.Forbidden,
        ErrorMessage = message
    };

    public static TimeResult Invalid(string message) => new()
    {
        Reason = TaskFailureReason.Invalid,
        ErrorMessage = message
    };

    public static TimeResult Failed(string message) => new()
    {
        Reason = TaskFailureReason.Failed,
        ErrorMessage = message
    };
}