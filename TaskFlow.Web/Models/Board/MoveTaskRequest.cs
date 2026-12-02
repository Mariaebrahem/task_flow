namespace TaskFlow.Web.Models.Boards;

// Body of the drag-and-drop request sent by kanban.js.
public sealed record MoveTaskRequest(
    Guid TaskId,
    Guid TargetColumnId,
    int TargetIndex);