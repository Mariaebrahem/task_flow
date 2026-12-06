using TaskFlow.Services.Tasks.Assignments.Models;

namespace TaskFlow.Services.Tasks.Assignments;

public interface ITaskAssignmentService
{
    Task<TaskAssignmentDetails?> GetAssignmentDetailsAsync(
        Guid taskId,
        string userId);

    // Board page: eligible members plus assigned user ids for every task
    // on the board, in one round trip. Null when the board is missing,
    // archived or unreadable.
    Task<BoardAssignmentOptions?> GetBoardAssignmentOptionsAsync(
        Guid boardId,
        string userId);

    Task<bool> UpdateAssigneesAsync(
        Guid taskId,
        string userId,
        IReadOnlyCollection<string> assigneeUserIds);
}