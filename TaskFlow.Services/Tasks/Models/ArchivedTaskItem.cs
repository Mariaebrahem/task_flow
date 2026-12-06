using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Tasks.Models;

// One row of the archived tasks page. ArchivedAt is the task's UpdatedAt:
// an archived task cannot be edited, so its last update is the moment it
// was archived.
public sealed class ArchivedTaskItem
{
    public Guid Id { get; set; }

    public Guid BoardColumnId { get; set; }

    public string ColumnName { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public TaskPriority Priority { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public bool CanRestore { get; set; }

    // Used only to evaluate CanRestore with the same rule as the board.
    public string CreatedByUserId { get; set; } = string.Empty;
}
