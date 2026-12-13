using TaskFlow.Services.Boards.Models;
using TaskFlow.Services.Projects.Models;

namespace TaskFlow.Services.Boards;

public interface IBoardService
{
    // Board operations
    Task<IReadOnlyList<BoardListItem>> GetBoardsAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId);

    Task<BoardDetails?> GetBoardAsync(
        Guid boardId,
        Guid? expectedProjectId,
        string userId);

    Task<BoardCreationResult> CreateBoardAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId,
        string name,
        string? description,
        bool isDefault);

    // Column operations
    Task<BoardColumnCreationResult> CreateColumnAsync(
        Guid boardId,
        string userId,
        string name,
        string? description,
        int? wipLimit,
        bool isCompleted);

    Task<bool> UpdateColumnAsync(
        Guid columnId,
        string userId,
        string name,
        string? description,
        int? wipLimit,
        bool isCompleted);

    Task<bool> ReorderColumnsAsync(
        Guid boardId,
        string userId,
        IReadOnlyList<Guid> orderedColumnIds);

    Task<bool> ArchiveColumnAsync(Guid columnId, string userId);

    Task<bool> UnarchiveColumnAsync(Guid columnId, string userId);

    Task<IReadOnlyList<BoardColumnItem>> GetArchivedColumnsAsync(
        Guid boardId,
        string userId);
    Task<bool> CanManageProjectBoardsAsync(
    Guid projectId,
    string userId);


    // Board name and description. Needs project-management rights: a
    // Workspace Owner/Admin or a Project Manager.
    Task<ProjectMemberOperationResult> UpdateBoardAsync(
        Guid boardId,
        string userId,
        string name,
        string? description);

    // Archiving never deletes anything: columns and tasks stay as they are
    // and the board simply stops appearing in normal lists. The default
    // board cannot be archived.
    Task<ProjectMemberOperationResult> ArchiveBoardAsync(
        Guid boardId,
        string userId);

    Task<ProjectMemberOperationResult> UnarchiveBoardAsync(
        Guid boardId,
        string userId);

    // Archived boards of one project that the user may restore.
    Task<IReadOnlyList<ArchivedBoardItem>> GetArchivedBoardsAsync(
        Guid projectId,
        string userId);


    // Moves a task to another column of the same board, or to another
    // place in its own column. targetIndex is the zero-based place among
    // the column's visible (unarchived) tasks; a value past the end puts
    // the task last. A column's WIP limit blocks moves into it from other
    // columns. Needs write access to the project (Viewers cannot move).
    Task<ProjectMemberOperationResult> MoveTaskAsync(
        Guid taskId,
        string userId,
        Guid targetColumnId,
        int targetIndex);

}