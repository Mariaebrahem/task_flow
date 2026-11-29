namespace TaskFlow.Services.Tasks.TimeTracking;

public interface ITimeTrackingService
{
    // Null when the task does not exist or the user cannot read it.
    Task<TaskTimeDetails?> GetTaskTimeAsync(Guid taskId, string userId);

    // For the navbar indicator; also auto-stops a timer left running too long.
    Task<ActiveTimerView?> GetMyActiveTimerAsync(string userId);

    Task<TimeResult> StartTimerAsync(Guid taskId, string userId);
    Task<TimeResult> PauseTimerAsync(Guid taskId, string userId);
    Task<TimeResult> ResumeTimerAsync(Guid taskId, string userId);
    Task<TimeResult> StopTimerAsync(Guid taskId, string userId);

    Task<TimeResult> AddEntryAsync(
        Guid taskId, string userId,
        DateTime date, int durationMinutes, string? description);

    Task<TimeResult> UpdateEntryAsync(
        Guid taskId, Guid entryId, string userId,
        DateTime date, int durationMinutes, string? description);

    Task<TimeResult> DeleteEntryAsync(Guid taskId, Guid entryId, string userId);
}