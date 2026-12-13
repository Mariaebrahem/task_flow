
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Boards.Models;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Projects.Models;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Boards;

public sealed class BoardService : IBoardService
{
    private readonly ApplicationDbContext _dbContext;

    public BoardService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ---------------------------------------------------------
    // Authorization helpers
    // ---------------------------------------------------------

    private IQueryable<Project> GetAccessibleProjects(string userId)
    {
        return _dbContext.Projects.ReadableBy(userId);
    }

    private IQueryable<Project> GetManageableProjects(string userId)
    {
        return _dbContext.Projects.ManageableBy(userId);
    }

    private async Task<bool> CanManageBoardAsync(
        Guid boardId,
        string userId)
    {
        return await _dbContext.Boards
            .AnyAsync(board =>
                board.Id == boardId &&
                !board.IsArchived &&
                GetManageableProjects(userId)
                    .Any(project => project.Id == board.ProjectId));
    }

    // ---------------------------------------------------------
    // Get boards
    // ---------------------------------------------------------

    public async Task<IReadOnlyList<BoardListItem>> GetBoardsAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<BoardListItem>();
        }

        var accessibleProjects = GetAccessibleProjects(userId)
            .Where(project => project.Id == projectId);

        if (expectedTeamId.HasValue)
        {
            accessibleProjects = accessibleProjects
                .Where(project => project.TeamId == expectedTeamId.Value);
        }

        return await _dbContext.Boards
            .AsNoTracking()
            .Where(board =>
                board.ProjectId == projectId &&
                !board.IsArchived &&
                accessibleProjects.Any(
                    project => project.Id == board.ProjectId))
            .OrderByDescending(board => board.IsDefault)
            .ThenBy(board => board.Name)
            .Select(board => new BoardListItem
            {
                Id = board.Id,
                Name = board.Name,
                Description = board.Description,
                IsDefault = board.IsDefault,
                CreatedAt = board.CreatedAt,
                ColumnCount = board.Columns.Count
            })
            .ToListAsync();
    }

    // ---------------------------------------------------------
    // Get board details
    // ---------------------------------------------------------

    public async Task<BoardDetails?> GetBoardAsync(
        Guid boardId,
        Guid? expectedProjectId,
        string userId)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var query = _dbContext.Boards
            .AsNoTracking()
            .Where(board =>
                board.Id == boardId &&
                !board.IsArchived &&
                GetAccessibleProjects(userId)
                    .Any(project => project.Id == board.ProjectId));

        if (expectedProjectId.HasValue)
        {
            query = query.Where(
                board => board.ProjectId == expectedProjectId.Value);
        }

        return await query
            .Select(board => new BoardDetails
            {
                Id = board.Id,
                ProjectId = board.ProjectId,
                Name = board.Name,
                Description = board.Description,
                IsDefault = board.IsDefault,
                CreatedAt = board.CreatedAt,

                Columns = board.Columns
                    .Where(column => !column.IsArchived)
                    .OrderBy(column => column.Position)
                    .Select(column => new BoardColumnItem
                    {
                        Id = column.Id,
                        Name = column.Name,
                        Description = column.Description,
                        Position = column.Position,
                        WipLimit = column.WipLimit,
                        IsDefault = column.IsDefault,
                        IsCompleted = column.IsCompleted,
                        IsArchived = false,
                        ArchivedAt = null
                    })
                    .ToList()
            })
            .SingleOrDefaultAsync();
    }

    // ---------------------------------------------------------
    // Create board
    // ---------------------------------------------------------

    public async Task<BoardCreationResult> CreateBoardAsync(
        Guid projectId,
        Guid? expectedTeamId,
        string userId,
        string name,
        string? description,
        bool isDefault)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return BoardCreationResult.Failure(
                "A valid project and authenticated user are required.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;

        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return BoardCreationResult.Failure(
                "Board name must be between 1 and 150 characters.");
        }

        var normalizedDescription =
            string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim();

        if (normalizedDescription?.Length > 1000)
        {
            return BoardCreationResult.Failure(
                "Board description cannot exceed 1000 characters.");
        }

        var projectQuery = GetManageableProjects(userId)
            .Where(project => project.Id == projectId);

        if (expectedTeamId.HasValue)
        {
            projectQuery = projectQuery
                .Where(project => project.TeamId == expectedTeamId.Value);
        }

        // Project existence and its workspace in one query: the activity log
        // needs the workspace, and Board has no WorkspaceId column itself.
        var workspaceId = await projectQuery
            .Select(project => (Guid?)project.Team.WorkspaceId)
            .SingleOrDefaultAsync();

        if (workspaceId is null)
        {
            return BoardCreationResult.Failure(
                "The project could not be found or you do not have permission to manage it.");
        }

        var hasDefaultBoard = await _dbContext.Boards
            .AnyAsync(board =>
                board.ProjectId == projectId &&
                board.IsDefault);

        var shouldBeDefault = isDefault || !hasDefaultBoard;

        if (isDefault && hasDefaultBoard)
        {
            return BoardCreationResult.Failure(
                "This project already has a default board.");
        }

        var board = new Board
        {
            ProjectId = projectId,
            Name = trimmedName,
            Description = normalizedDescription,
            CreatedAt = DateTime.UtcNow,
            IsArchived = false,
            IsDefault = shouldBeDefault
        };

        // Every new board starts with three default columns.
        board.Columns.Add(new BoardColumn
        {
            BoardId = board.Id,
            Name = "To Do",
            Position = 0,
            IsDefault = true,
            IsCompleted = false
        });

        board.Columns.Add(new BoardColumn
        {
            BoardId = board.Id,
            Name = "In Progress",
            Position = 1,
            IsDefault = false,
            IsCompleted = false
        });

        board.Columns.Add(new BoardColumn
        {
            BoardId = board.Id,
            Name = "Done",
            Position = 2,
            IsDefault = false,
            IsCompleted = true
        });

        _dbContext.Boards.Add(board);

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: projectId,
            entityType: ActivityEntityTypes.Board,
            entityId: board.Id,
            actionType: ActivityActionType.Created,
            description: $"Board \"{trimmedName}\" was created.");

        try
        {
            await _dbContext.SaveChangesAsync();

            return BoardCreationResult.Success(board.Id);
        }
        catch (DbUpdateException)
        {
            return BoardCreationResult.Failure(
                "The board could not be created. Check whether its name or default status is already in use.");
        }
    }

    // ---------------------------------------------------------
    // Create column
    // ---------------------------------------------------------

    public async Task<BoardColumnCreationResult> CreateColumnAsync(
        Guid boardId,
        string userId,
        string name,
        string? description,
        int? wipLimit,
        bool isCompleted)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return BoardColumnCreationResult.Failure(
                "A valid board and authenticated user are required.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;

        if (trimmedName.Length == 0 || trimmedName.Length > 100)
        {
            return BoardColumnCreationResult.Failure(
                "Column name must be between 1 and 100 characters.");
        }

        if (wipLimit.HasValue && wipLimit.Value <= 0)
        {
            return BoardColumnCreationResult.Failure(
                "WIP limit must be greater than zero.");
        }

        var normalizedDescription =
            string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim();

        if (normalizedDescription?.Length > 500)
        {
            return BoardColumnCreationResult.Failure(
                "Column description cannot exceed 500 characters.");
        }

        if (!await CanManageBoardAsync(boardId, userId))
        {
            return BoardColumnCreationResult.Failure(
                "You do not have permission to manage this board.");
        }

        var board = await _dbContext.Boards
            .SingleOrDefaultAsync(board =>
                board.Id == boardId &&
                !board.IsArchived);

        if (board is null)
        {
            return BoardColumnCreationResult.Failure(
                "The board could not be found.");
        }

        var nextPosition = await _dbContext.BoardColumns
            .Where(column => column.BoardId == boardId && !column.IsArchived)
            .Select(column => (int?)column.Position)
            .MaxAsync() ?? -1;

        var column = new BoardColumn
        {
            BoardId = boardId,
            Name = trimmedName,
            Description = normalizedDescription,
            Position = nextPosition + 1,
            WipLimit = wipLimit,
            IsDefault = false,
            IsCompleted = isCompleted,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.BoardColumns.Add(column);

        try
        {
            await _dbContext.SaveChangesAsync();

            return BoardColumnCreationResult.Success(column.Id);
        }
        catch (DbUpdateException)
        {
            return BoardColumnCreationResult.Failure(
                "The column could not be created. Its name may already exist on this board.");
        }
    }

    // ---------------------------------------------------------
    // Update column
    // ---------------------------------------------------------

    public async Task<bool> UpdateColumnAsync(
        Guid columnId,
        string userId,
        string name,
        string? description,
        int? wipLimit,
        bool isCompleted)
    {
        if (columnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var trimmedName = name?.Trim() ?? string.Empty;

        if (trimmedName.Length == 0 ||
            trimmedName.Length > 100 ||
            (wipLimit.HasValue && wipLimit.Value <= 0))
        {
            return false;
        }

        var normalizedDescription =
            string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim();

        if (normalizedDescription?.Length > 500)
        {
            return false;
        }

        var column = await _dbContext.BoardColumns
            .Include(column => column.Board)
            .SingleOrDefaultAsync(column =>
                column.Id == columnId &&
                !column.IsArchived &&
                !column.Board.IsArchived);

        if (column is null ||
            !await CanManageBoardAsync(column.BoardId, userId))
        {
            return false;
        }

        column.Name = trimmedName;
        column.Description = normalizedDescription;
        column.WipLimit = wipLimit;
        column.IsCompleted = isCompleted;

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------
    // Reorder columns
    // ---------------------------------------------------------

    public async Task<bool> ReorderColumnsAsync(
        Guid boardId,
        string userId,
        IReadOnlyList<Guid> orderedColumnIds)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId) ||
            orderedColumnIds is null ||
            orderedColumnIds.Count == 0 ||
            orderedColumnIds.Any(id => id == Guid.Empty) ||
            orderedColumnIds.Distinct().Count() != orderedColumnIds.Count)
        {
            return false;
        }

        if (!await CanManageBoardAsync(boardId, userId))
        {
            return false;
        }

        var columns = await _dbContext.BoardColumns
            .Where(column => column.BoardId == boardId && !column.IsArchived)
            .ToListAsync();

        // Every existing column must appear exactly once.
        if (columns.Count != orderedColumnIds.Count ||
            !columns.Select(column => column.Id)
                .ToHashSet()
                .SetEquals(orderedColumnIds))
        {
            return false;
        }

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync();

        try
        {
            // First move every column to a unique temporary position.
            for (var index = 0; index < orderedColumnIds.Count; index++)
            {
                var column = columns.Single(
                    item => item.Id == orderedColumnIds[index]);

                column.Position = -(index + 1);
            }

            await _dbContext.SaveChangesAsync();

            // Then assign the final sequential positions.
            for (var index = 0; index < orderedColumnIds.Count; index++)
            {
                var column = columns.Single(
                    item => item.Id == orderedColumnIds[index]);

                column.Position = index;
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();

            return true;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return false;
        }

    }

    public async Task<bool> ArchiveColumnAsync(Guid columnId, string userId)
    {
        if (columnId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var column = await _dbContext.BoardColumns
            .Include(item => item.Board)
            .SingleOrDefaultAsync(item =>
                item.Id == columnId &&
                !item.IsArchived &&
                !item.Board.IsArchived);

        if (column is null ||
            column.IsDefault ||
            !await CanManageBoardAsync(column.BoardId, userId))
        {
            return false;
        }

        column.IsArchived = true;
        column.ArchivedAt = DateTime.UtcNow;
        column.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<bool> UnarchiveColumnAsync(Guid columnId, string userId)
    {
        if (columnId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var column = await _dbContext.BoardColumns
            .Include(item => item.Board)
            .SingleOrDefaultAsync(item =>
                item.Id == columnId &&
                item.IsArchived &&
                !item.Board.IsArchived);

        if (column is null ||
            !await CanManageBoardAsync(column.BoardId, userId))
        {
            return false;
        }

        var nextPosition = await _dbContext.BoardColumns
            .Where(item =>
                item.BoardId == column.BoardId &&
                !item.IsArchived)
            .Select(item => (int?)item.Position)
            .MaxAsync() ?? -1;

        column.IsArchived = false;
        column.ArchivedAt = null;
        column.UpdatedAt = DateTime.UtcNow;
        column.Position = nextPosition + 1;

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<BoardColumnItem>> GetArchivedColumnsAsync(
        Guid boardId,
        string userId)
    {
        if (boardId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<BoardColumnItem>();
        }

        if (!await CanManageBoardAsync(boardId, userId))
        {
            return Array.Empty<BoardColumnItem>();
        }

        return await _dbContext.BoardColumns
            .AsNoTracking()
            .Where(item => item.BoardId == boardId && item.IsArchived)
            .OrderByDescending(item => item.ArchivedAt)
            .ThenBy(item => item.Name)
            .Select(item => new BoardColumnItem
            {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description,
                Position = item.Position,
                WipLimit = item.WipLimit,
                IsDefault = item.IsDefault,
                IsCompleted = item.IsCompleted,
                IsArchived = item.IsArchived,
                ArchivedAt = item.ArchivedAt
            })
            .ToListAsync();
    }

    public async Task<bool> CanManageProjectBoardsAsync(
    Guid projectId,
    string userId)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        return await GetManageableProjects(userId)
            .AnyAsync(project => project.Id == projectId);
    }


    // ---------------------------------------------------------
    // Edit, archive and restore a board
    //
    // All of these need project-management rights (the same rule as
    // GetManageableProjects). Someone who cannot see the board gets
    // "Board not found." so its existence is never revealed.
    // ---------------------------------------------------------

    // ---------------------------------------------------------
    // Update Board 
    // ---------------------------------------------------------
    public async Task<ProjectMemberOperationResult> UpdateBoardAsync(
        Guid boardId,
        string userId,
        string name,
        string? description)
    {
        var state = await GetBoardManagementStateAsync(boardId, userId);

        if (state is null ||
            !state.CanSee ||
            state.IsBoardArchived ||
            state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Board not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to edit this board.");
        }

        var trimmedName = name?.Trim() ?? string.Empty;

        if (trimmedName.Length == 0 || trimmedName.Length > 150)
        {
            return ProjectMemberOperationResult.Failure(
                "Board name must be between 1 and 150 characters.");
        }

        var normalizedDescription =
            string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim();

        if (normalizedDescription?.Length > 1000)
        {
            return ProjectMemberOperationResult.Failure(
                "Board description cannot exceed 1000 characters.");
        }

        var board = await _dbContext.Boards
            .SingleOrDefaultAsync(item =>
                item.Id == boardId && !item.IsArchived);

        if (board is null)
        {
            return ProjectMemberOperationResult.Failure("Board not found.");
        }

        // Board names are unique inside a project, archived boards included.
        var nameInUse = await _dbContext.Boards
            .AnyAsync(item =>
                item.ProjectId == board.ProjectId &&
                item.Id != boardId &&
                item.Name == trimmedName);

        if (nameInUse)
        {
            return ProjectMemberOperationResult.Failure(
                "Another board in this project already uses that name.");
        }

        board.Name = trimmedName;
        board.Description = normalizedDescription;
        board.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: state.WorkspaceId,
            projectId: board.ProjectId,
            entityType: ActivityEntityTypes.Board,
            entityId: board.Id,
            actionType: ActivityActionType.Updated,
            description: $"Board \"{trimmedName}\" was updated.");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The board could not be updated.");
        }
    }

    // ---------------------------------------------------------
    // Archive Board: Archiving never deletes anything: columns and tasks stay as they are
    // ---------------------------------------------------------
    public async Task<ProjectMemberOperationResult> ArchiveBoardAsync(
        Guid boardId,
        string userId)
    {
        var state = await GetBoardManagementStateAsync(boardId, userId);

        if (state is null || !state.CanSee || state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Board not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to archive this board.");
        }

        if (state.IsBoardArchived)
        {
            return ProjectMemberOperationResult.Failure(
                "This board is already archived.");
        }

        if (state.IsDefault)
        {
            return ProjectMemberOperationResult.Failure(
                "The default board cannot be archived.");
        }

        var board = await _dbContext.Boards
            .SingleOrDefaultAsync(item =>
                item.Id == boardId && !item.IsArchived);

        if (board is null)
        {
            return ProjectMemberOperationResult.Failure(
                "This board is already archived.");
        }

        board.IsArchived = true;
        board.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: state.WorkspaceId,
            projectId: board.ProjectId,
            entityType: ActivityEntityTypes.Board,
            entityId: board.Id,
            actionType: ActivityActionType.Archived,
            description: $"Board \"{board.Name}\" was archived.");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The board could not be archived.");
        }
    }

    // ---------------------------------------------------------
    // Unarchive Board
    // ---------------------------------------------------------
    public async Task<ProjectMemberOperationResult> UnarchiveBoardAsync(
        Guid boardId,
        string userId)
    {
        var state = await GetBoardManagementStateAsync(boardId, userId);

        if (state is null || !state.CanSee || state.IsParentArchived)
        {
            return ProjectMemberOperationResult.Failure("Board not found.");
        }

        if (!state.CanManage)
        {
            return ProjectMemberOperationResult.Failure(
                "You do not have permission to restore this board.");
        }

        if (!state.IsBoardArchived)
        {
            return ProjectMemberOperationResult.Failure(
                "This board is not archived.");
        }

        var board = await _dbContext.Boards
            .SingleOrDefaultAsync(item =>
                item.Id == boardId && item.IsArchived);

        if (board is null)
        {
            return ProjectMemberOperationResult.Failure(
                "This board is not archived.");
        }

        board.IsArchived = false;
        board.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: state.WorkspaceId,
            projectId: board.ProjectId,
            entityType: ActivityEntityTypes.Board,
            entityId: board.Id,
            actionType: ActivityActionType.Restored,
            description: $"Board \"{board.Name}\" was restored.");

        try
        {
            await _dbContext.SaveChangesAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            return ProjectMemberOperationResult.Failure(
                "The board could not be restored.");
        }
    }

    // ---------------------------------------------------------
    // Get Archived Boards
    // ---------------------------------------------------------
    public async Task<IReadOnlyList<ArchivedBoardItem>> GetArchivedBoardsAsync(
        Guid projectId,
        string userId)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ArchivedBoardItem>();
        }

        return await _dbContext.Boards
            .AsNoTracking()
            .Where(board =>
                board.ProjectId == projectId &&
                board.IsArchived &&
                GetManageableProjects(userId)
                    .Any(project => project.Id == board.ProjectId))
            .OrderBy(board => board.Name)
            .Select(board => new ArchivedBoardItem(
                board.Id,
                board.ProjectId,
                board.Name,
                board.Description,
                board.Columns.Count,
                board.UpdatedAt))
            .ToListAsync();
    }

    // ---------------------------------------------------------
    // What the user can do around one board, archived boards included
    // (restoring needs to see them). Null when the board does not exist.
    // ---------------------------------------------------------
    private async Task<BoardManagementState?> GetBoardManagementStateAsync(
        Guid boardId,
        string userId)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _dbContext.Boards
            .AsNoTracking()
            .Where(board => board.Id == boardId)
            .Select(board => new BoardManagementState(
                board.Project.Team.WorkspaceId,
                // CanSee: mirrors ProjectAccess.ReadableBy.
                board.Project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                (board.Project.Team.Workspace.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive) &&
                 board.Project.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive)) ||
                (!board.Project.IsPrivate &&
                 board.Project.Team.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive) &&
                 board.Project.Team.Workspace.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive)) ||
                (!board.Project.IsPrivate &&
                 !board.Project.Team.IsPrivate &&
                 board.Project.Team.Workspace.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive)),
                // CanManage: mirrors ProjectAccess.ManageableBy.
                board.Project.Team.Workspace.Members.Any(member =>
                    member.UserId == userId &&
                    member.IsActive &&
                    (member.Role == WorkspaceRole.Owner ||
                     member.Role == WorkspaceRole.Admin)) ||
                (!board.Project.Team.Workspace.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive &&
                     member.Role == WorkspaceRole.Viewer) &&
                 board.Project.Team.Workspace.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive) &&
                 board.Project.Members.Any(member =>
                     member.UserId == userId &&
                     member.IsActive &&
                     member.Role == ProjectRole.Manager)),
                board.IsArchived,
                board.IsDefault,
                board.Project.IsArchived ||
                board.Project.Team.IsArchived ||
                board.Project.Team.Workspace.IsArchived))
            .SingleOrDefaultAsync();
    }

    // WorkspaceId      = the workspace that owns the board's project, for activity logs
    // CanSee           = ProjectAccess.ReadableBy rule
    // CanManage        = ProjectAccess.ManageableBy rule
    // IsParentArchived = the project, its team or its workspace is archived
    private sealed record BoardManagementState(
        Guid WorkspaceId,
        bool CanSee,
        bool CanManage,
        bool IsBoardArchived,
        bool IsDefault,
        bool IsParentArchived);


    // ---------------------------------------------------------
    // Move a task (drag and drop)
    //
    // Task positions are unique per column (including archived tasks),
    // so the new order is written in two steps inside one transaction:
    // first every affected task gets a unique negative position, then the
    // final 0..n-1 positions. This is the same technique
    // ReorderColumnsAsync uses.
    // ---------------------------------------------------------

    private IQueryable<Project> GetWritableProjects(string userId)
    {
        return _dbContext.Projects.WritableBy(userId);
    }

    public async Task<ProjectMemberOperationResult> MoveTaskAsync(
        Guid taskId,
        string userId,
        Guid targetColumnId,
        int targetIndex)
    {
        if (taskId == Guid.Empty ||
            targetColumnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId) ||
            targetIndex < 0)
        {
            return ProjectMemberOperationResult.Failure(
                "A valid task, column and position are required.");
        }

        var task = await _dbContext.Tasks
            .Include(item => item.BoardColumn)
            .Include(item => item.Assignees)
            .SingleOrDefaultAsync(item =>
                item.Id == taskId && !item.IsArchived);

        if (task is null)
        {
            return ProjectMemberOperationResult.Failure("Task not found.");
        }

        var boardId = task.BoardColumn.BoardId;

        var canRead = await _dbContext.Boards
            .AnyAsync(board =>
                board.Id == boardId &&
                !board.IsArchived &&
                GetAccessibleProjects(userId)
                    .Any(project => project.Id == board.ProjectId));

        if (!canRead)
        {
            return ProjectMemberOperationResult.Failure("Task not found.");
        }

        var canWrite = await _dbContext.Boards
            .AnyAsync(board =>
                board.Id == boardId &&
                GetWritableProjects(userId)
                    .Any(project => project.Id == board.ProjectId));

        if (!canWrite)
        {
            return ProjectMemberOperationResult.Failure(
                "You have view-only access to this project, so you cannot move tasks.");
        }

        // Tasks can only move inside their own board.
        var targetColumn = await _dbContext.BoardColumns
            .Include(column => column.Board)
                .ThenInclude(board => board.Project)
                    .ThenInclude(project => project.Team)
            .SingleOrDefaultAsync(column =>
                column.Id == targetColumnId &&
                column.BoardId == boardId &&
                !column.IsArchived &&
                !column.Board.IsArchived);

        if (targetColumn is null)
        {
            return ProjectMemberOperationResult.Failure(
                "The destination column was not found on this board.");
        }

        var sourceColumn = task.BoardColumn;
        var sameColumn = sourceColumn.Id == targetColumn.Id;

        // Every task of the destination (archived ones too, they still own
        // a position), in order, without the task being moved.
        var destinationTasks = await _dbContext.Tasks
            .Where(item =>
                item.BoardColumnId == targetColumn.Id &&
                item.Id != task.Id)
            .OrderBy(item => item.Position)
            .ToListAsync();

        if (!sameColumn && targetColumn.WipLimit.HasValue)
        {
            var activeCount = destinationTasks.Count(item => !item.IsArchived);

            if (activeCount >= targetColumn.WipLimit.Value)
            {
                return ProjectMemberOperationResult.Failure(
                    $"The \"{targetColumn.Name}\" column has reached its WIP limit of {targetColumn.WipLimit.Value}.");
            }
        }

        // targetIndex counts visible tasks only; find where that is in the
        // full list. Past the end means last.
        var insertAt = destinationTasks.Count;
        var visibleSeen = 0;

        for (var index = 0; index < destinationTasks.Count; index++)
        {
            if (destinationTasks[index].IsArchived)
            {
                continue;
            }

            if (visibleSeen == targetIndex)
            {
                insertAt = index;
                break;
            }

            visibleSeen++;
        }

        destinationTasks.Insert(insertAt, task);

        var sourceTasks = sameColumn
            ? new List<TaskEntity>()
            : await _dbContext.Tasks
                .Where(item =>
                    item.BoardColumnId == sourceColumn.Id &&
                    item.Id != task.Id)
                .OrderBy(item => item.Position)
                .ToListAsync();

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync();

        try
        {
            // Step 1: unique temporary positions.
            for (var index = 0; index < destinationTasks.Count; index++)
            {
                destinationTasks[index].Position = -(index + 1);
            }

            for (var index = 0; index < sourceTasks.Count; index++)
            {
                sourceTasks[index].Position = -(index + 1);
            }

            if (!sameColumn)
            {
                var now = DateTime.UtcNow;

                task.BoardColumnId = targetColumn.Id;
                task.UpdatedAt = now;
                task.CompletedAt = targetColumn.IsCompleted
                    ? task.CompletedAt ?? now
                    : null;

                // Logged inside the same transaction: if the move fails and
                // rolls back, the activity row rolls back with it.
                _dbContext.LogActivity(
                    actorUserId: userId,
                    workspaceId: targetColumn.Board.Project.Team.WorkspaceId,
                    projectId: targetColumn.Board.ProjectId,
                    entityType: ActivityEntityTypes.Task,
                    entityId: task.Id,
                    actionType: ActivityActionType.Moved,
                    description: $"Task \"{task.Title}\" moved from \"{sourceColumn.Name}\" to \"{targetColumn.Name}\".",
                    oldValue: sourceColumn.Name,
                    newValue: targetColumn.Name);

                var recipients = NotificationRecipients.Excluding(
                    task.Assignees
                        .Select(assignee => assignee.UserId)
                        .Append(task.CreatedByUserId),
                    userId);

                if (recipients.Count > 0)
                {
                    var actorName = await NotificationRecipients.DisplayNameAsync(
                        _dbContext,
                        userId);

                    NotificationType type;
                    string title;
                    string message;

                    if (!sourceColumn.IsCompleted && targetColumn.IsCompleted)
                    {
                        type = NotificationType.TaskCompleted;
                        title = "Task completed";
                        message = $"{actorName} completed \"{task.Title}\".";
                    }
                    else if (sourceColumn.IsCompleted && !targetColumn.IsCompleted)
                    {
                        type = NotificationType.TaskReopened;
                        title = "Task reopened";
                        message = $"{actorName} reopened \"{task.Title}\".";
                    }
                    else
                    {
                        type = NotificationType.TaskStatus;
                        title = "Task moved";
                        message = $"{actorName} moved \"{task.Title}\" from \"{sourceColumn.Name}\" to \"{targetColumn.Name}\".";
                    }

                    foreach (var recipientId in recipients)
                    {
                        _dbContext.AddNotification(
                            userId: recipientId,
                            type: type,
                            title: title,
                            message: message,
                            relatedEntityType: ActivityEntityTypes.Task,
                            relatedEntityId: task.Id,
                            actionUrl: $"/Task/Details/{task.Id}");
                    }
                }
            }

            await _dbContext.SaveChangesAsync();

            // Step 2: final sequential positions.
            for (var index = 0; index < destinationTasks.Count; index++)
            {
                destinationTasks[index].Position = index;
            }

            for (var index = 0; index < sourceTasks.Count; index++)
            {
                sourceTasks[index].Position = index;
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();

            return ProjectMemberOperationResult.Success();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            return ProjectMemberOperationResult.Failure(
                "The task could not be moved. Refresh the board and try again.");
        }
    }

}
