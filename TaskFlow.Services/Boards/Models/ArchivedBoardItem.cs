namespace TaskFlow.Services.Boards.Models;

// One row of the "Archived boards" page. ArchivedAt is the board's
// UpdatedAt: an archived board cannot be edited, so the last update is the
// moment it was archived.
public sealed record ArchivedBoardItem(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Description,
    int ColumnCount,
    DateTime? ArchivedAt);