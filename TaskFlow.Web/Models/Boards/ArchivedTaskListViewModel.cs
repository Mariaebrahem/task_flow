using TaskFlow.Services.Tasks.Models;

namespace TaskFlow.Web.Models.Boards;

public sealed class ArchivedTaskListViewModel
{
    public Guid BoardId { get; init; }

    public string BoardName { get; init; } = string.Empty;

    public Guid ProjectId { get; init; }

    public Guid? BoardColumnId { get; init; }

    public string? ColumnName { get; init; }

    public IReadOnlyList<ArchivedTaskItem> Tasks { get; init; }
        = Array.Empty<ArchivedTaskItem>();
}
