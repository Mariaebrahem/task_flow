using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Tasks.Models;

public class TaskListItem
{
    public Guid Id { get; set; }

    public Guid BoardColumnId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public TaskPriority Priority { get; set; }

    public DateTime? StartDate { get; set; }

    public DateTime? DueDate { get; set; }

    public int? EstimatedMinutes { get; set; }

    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public int ChecklistTotal { get; set; }

    public int ChecklistDone { get; set; }

    public int SubtasksCount { get; set; }

    public int SubtasksDone { get; set; }

    public int CommentsCount { get; set; }

    public IReadOnlyList<TaskLabelListItem> Labels { get; set; } = Array.Empty<TaskLabelListItem>();

    public int Position { get; set; }

    public bool IsCompleted { get; set; }

    public bool IsArchived { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;

    // Whether the current user may edit, archive or delete this task.
    public bool CanEdit { get; set; }
}

public class TaskLabelListItem
{
    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#808080";
}