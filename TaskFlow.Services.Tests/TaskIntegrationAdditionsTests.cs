using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Tasks;
using TaskFlow.Services.Tasks.Comments;
using TaskFlow.Services.Tasks.Duplication;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tests;

public sealed class TaskIntegrationAdditionsTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private ApplicationDbContext _dbContext = null!;
    private string _userId = null!;
    private Guid _workspaceId;
    private Guid _teamId;
    private Guid _projectId;
    private Guid _boardId;
    private Guid _columnId;
    private Guid _taskId;

    public TaskIntegrationAdditionsTests()
    {
        _connectionString =
            Environment.GetEnvironmentVariable("TASKFLOW_TEST_CONNECTION")
            ?? "Server=localhost;Database=TaskFlowDB_Phase2_Test;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";
    }

    private ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_connectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    public async System.Threading.Tasks.Task InitializeAsync()
    {
        _dbContext = CreateDbContext();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var user = new ApplicationUser
        {
            Id = $"user_{suffix}",
            UserName = $"tester_{suffix}@taskflow.test",
            NormalizedUserName = $"TESTER_{suffix}@TASKFLOW.TEST",
            Email = $"tester_{suffix}@taskflow.test",
            NormalizedEmail = $"TESTER_{suffix}@TASKFLOW.TEST",
            FirstName = "Test",
            LastName = "User",
            IsActive = true,
            EmailConfirmed = true
        };

        var workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = $"WS_{suffix}",
            CreatedAt = DateTime.UtcNow
        };

        var workspaceMember = new WorkspaceMember
        {
            WorkspaceId = workspace.Id,
            UserId = user.Id,
            Role = WorkspaceRole.Owner,
            JoinedAt = DateTime.UtcNow
        };

        var team = new Team
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            Name = $"Team_{suffix}",
            CreatedAt = DateTime.UtcNow
        };

        var teamMember = new TeamMember
        {
            TeamId = team.Id,
            UserId = user.Id,
            Role = TeamRole.Lead,
            JoinedAt = DateTime.UtcNow
        };

        var project = new Project
        {
            Id = Guid.NewGuid(),
            TeamId = team.Id,
            Name = $"Proj_{suffix}",
            CreatedAt = DateTime.UtcNow
        };

        var projectMember = new ProjectMember
        {
            ProjectId = project.Id,
            UserId = user.Id,
            Role = ProjectRole.Manager,
            JoinedAt = DateTime.UtcNow
        };

        var board = new Board
        {
            Id = Guid.NewGuid(),
            ProjectId = project.Id,
            Name = "Main Board",
            CreatedAt = DateTime.UtcNow
        };

        var column = new BoardColumn
        {
            Id = Guid.NewGuid(),
            BoardId = board.Id,
            Name = "In Progress",
            Position = 0,
            WipLimit = 1,
            CreatedAt = DateTime.UtcNow
        };

        var task = new TaskEntity
        {
            Id = Guid.NewGuid(),
            BoardColumnId = column.Id,
            CreatedByUserId = user.Id,
            Title = "Initial Task",
            Priority = TaskPriority.Medium,
            Position = 0,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.Users.Add(user);
        _dbContext.Workspaces.Add(workspace);
        _dbContext.WorkspaceMembers.Add(workspaceMember);
        _dbContext.Teams.Add(team);
        _dbContext.TeamMembers.Add(teamMember);
        _dbContext.Projects.Add(project);
        _dbContext.ProjectMembers.Add(projectMember);
        _dbContext.Boards.Add(board);
        _dbContext.BoardColumns.Add(column);
        _dbContext.Tasks.Add(task);

        await _dbContext.SaveChangesAsync();
        _dbContext.ChangeTracker.Clear();

        _userId = user.Id;
        _workspaceId = workspace.Id;
        _teamId = team.Id;
        _projectId = project.Id;
        _boardId = board.Id;
        _columnId = column.Id;
        _taskId = task.Id;
    }

    public async System.Threading.Tasks.Task DisposeAsync()
    {
        await _dbContext.DisposeAsync();

        await using var cleanup = CreateDbContext();

        var taskIds = await cleanup.Tasks
            .Where(t => t.BoardColumnId == _columnId)
            .Select(t => t.Id)
            .ToListAsync();

        await cleanup.TaskComments.Where(c => taskIds.Contains(c.TaskId)).ExecuteDeleteAsync();
        await cleanup.Tasks.Where(t => t.BoardColumnId == _columnId).ExecuteDeleteAsync();
        await cleanup.BoardColumns.Where(c => c.Id == _columnId).ExecuteDeleteAsync();
        await cleanup.Boards.Where(b => b.Id == _boardId).ExecuteDeleteAsync();
        await cleanup.ProjectMembers.Where(pm => pm.ProjectId == _projectId).ExecuteDeleteAsync();
        await cleanup.Projects.Where(p => p.Id == _projectId).ExecuteDeleteAsync();
        await cleanup.TeamMembers.Where(tm => tm.TeamId == _teamId).ExecuteDeleteAsync();
        await cleanup.Teams.Where(t => t.Id == _teamId).ExecuteDeleteAsync();
        await cleanup.WorkspaceMembers.Where(wm => wm.WorkspaceId == _workspaceId).ExecuteDeleteAsync();
        await cleanup.ActivityLogs.Where(l => l.WorkspaceId == _workspaceId).ExecuteDeleteAsync();
        await cleanup.Workspaces.Where(w => w.Id == _workspaceId).ExecuteDeleteAsync();
        await cleanup.Users.Where(u => u.Id == _userId).ExecuteDeleteAsync();
    }

    [Fact]
    public async System.Threading.Tasks.Task UpdateTaskAsync_WithStaleRowVersion_ReturnsConcurrencyError()
    {
        var taskService = new TaskService(_dbContext);

        var initialDetails = await taskService.GetTaskAsync(_taskId, null, _userId);
        Assert.NotNull(initialDetails);
        var staleRowVersion = initialDetails!.RowVersion;
        Assert.NotEmpty(staleRowVersion);

        // First user saves changes
        var firstUpdate = await taskService.UpdateTaskAsync(
            _taskId,
            _userId,
            "Updated By First User",
            null,
            TaskPriority.High,
            null,
            null,
            null,
            staleRowVersion);

        Assert.True(firstUpdate.Succeeded);

        // Simulate a separate HTTP request with a fresh DbContext and the old RowVersion
        await using var secondContext = CreateDbContext();
        var secondTaskService = new TaskService(secondContext);

        var secondUpdate = await secondTaskService.UpdateTaskAsync(
            _taskId,
            _userId,
            "Conflicting Edit",
            null,
            TaskPriority.Low,
            null,
            null,
            null,
            staleRowVersion);

        Assert.False(secondUpdate.Succeeded);
        Assert.Contains("modified by another user", secondUpdate.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async System.Threading.Tasks.Task DuplicateAsync_WhenColumnAtWipLimit_ReturnsForbiddenWithExactMessage()
    {
        var duplicationService = new TaskDuplicationService(_dbContext);

        var result = await duplicationService.DuplicateAsync(_taskId, _userId);

        Assert.False(result.Succeeded);
        Assert.Equal("The \"In Progress\" column has reached its WIP limit of 1.", result.ErrorMessage);
    }

    [Fact]
    public async System.Threading.Tasks.Task DuplicateAsync_And_AddCommentAsync_WriteExpectedActivityLogs()
    {
        var column = await _dbContext.BoardColumns.SingleAsync(c => c.Id == _columnId);
        column.WipLimit = 5;
        await _dbContext.SaveChangesAsync();
        _dbContext.ChangeTracker.Clear();

        var duplicationService = new TaskDuplicationService(_dbContext);
        var dupResult = await duplicationService.DuplicateAsync(_taskId, _userId);
        Assert.True(dupResult.Succeeded);
        Assert.NotNull(dupResult.NewTaskId);

        var commentService = new TaskCommentService(_dbContext);
        var commentResult = await commentService.AddCommentAsync(
            _taskId,
            _userId,
            "Integration test comment",
            parentCommentId: null);
        Assert.True(commentResult.Succeeded);

        var logs = await _dbContext.ActivityLogs
            .AsNoTracking()
            .Where(l => l.ProjectId == _projectId)
            .ToListAsync();

        Assert.Contains(logs, l =>
            l.EntityType == ActivityEntityTypes.Task &&
            l.EntityId == dupResult.NewTaskId!.Value &&
            l.ActionType == ActivityActionType.Created &&
            l.Description!.Contains("duplicated from", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(logs, l =>
            l.EntityType == ActivityEntityTypes.Task &&
            l.EntityId == _taskId &&
            l.ActionType == ActivityActionType.Commented);
    }
}