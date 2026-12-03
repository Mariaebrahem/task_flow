using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Dashboard.Models;

// One row of "My Tasks": open, unarchived tasks assigned to the user in a
// project they can still read.
public sealed record MyTaskItem(
    Guid TaskId,
    string Title,
    TaskPriority Priority,
    DateTime? DueDate,
    string ProjectName,
    string BoardName,
    string ColumnName,
    bool IsOverdue);