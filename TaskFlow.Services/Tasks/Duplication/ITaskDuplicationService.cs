using TaskFlow.Services.Tasks.Models;

namespace TaskFlow.Services.Tasks.Duplication;

public class TaskDuplicationResult
{
    public bool Succeeded { get; set; }
    public TaskFailureReason Reason { get; set; }
    public string? ErrorMessage { get; set; }
    public Guid? NewTaskId { get; set; }

    public static TaskDuplicationResult Success(Guid id) =>
        new() { Succeeded = true, NewTaskId = id };

    public static TaskDuplicationResult NotFound() => new()
    {
        Reason = TaskFailureReason.NotFound,
        ErrorMessage = "The task could not be found."
    };

    public static TaskDuplicationResult Forbidden(string message) => new()
    {
        Reason = TaskFailureReason.Forbidden,
        ErrorMessage = message
    };

    public static TaskDuplicationResult Failed(string message) => new()
    {
        Reason = TaskFailureReason.Failed,
        ErrorMessage = message
    };
}

public interface ITaskDuplicationService
{
    Task<TaskDuplicationResult> DuplicateAsync(Guid taskId, string userId);
}