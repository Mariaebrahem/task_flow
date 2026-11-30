using TaskFlow.Services.Tasks.Models;

namespace TaskFlow.Services.Tasks.Search;

public class SavedFilterView
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}

public class SavedFilterResult
{
    public bool Succeeded { get; set; }
    public TaskFailureReason Reason { get; set; }
    public string? ErrorMessage { get; set; }

    public static SavedFilterResult Success() => new() { Succeeded = true };

    public static SavedFilterResult NotFound() => new()
    {
        Reason = TaskFailureReason.NotFound,
        ErrorMessage = "The saved filter could not be found."
    };

    public static SavedFilterResult Invalid(string message) => new()
    {
        Reason = TaskFailureReason.Invalid,
        ErrorMessage = message
    };

    public static SavedFilterResult Failed(string message) => new()
    {
        Reason = TaskFailureReason.Failed,
        ErrorMessage = message
    };
}