using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Projects;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tasks.Duplication;

public sealed class TaskDuplicationService : ITaskDuplicationService
{
    private const string Prefix = "Copy of ";
    private const int MaxTitleLength = 200;

    private readonly ApplicationDbContext _dbContext;

    public TaskDuplicationService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TaskDuplicationResult> DuplicateAsync(
        Guid taskId, string userId)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return TaskDuplicationResult.NotFound();

        var source = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && !t.BoardColumn.Board.IsArchived)
            .Select(t => new
            {
                t.BoardColumnId,
                ColumnName = t.BoardColumn.Name,
                ColumnWipLimit = t.BoardColumn.WipLimit,
                ProjectId = t.BoardColumn.Board.ProjectId,
                WorkspaceId = t.BoardColumn.Board.Project.Team.WorkspaceId,
                t.Title,
                t.Description,
                t.Priority,
                t.StartDate,
                t.DueDate,
                t.EstimatedMinutes,
                t.IsArchived,
                IsCompletedColumn = t.BoardColumn.IsCompleted
            })
            .SingleOrDefaultAsync();

        if (source is null) return TaskDuplicationResult.NotFound();

        if (!await _dbContext.Projects.ReadableBy(userId)
                .AnyAsync(p => p.Id == source.ProjectId))
            return TaskDuplicationResult.NotFound();

        if (!await _dbContext.Projects.WritableBy(userId)
                .AnyAsync(p => p.Id == source.ProjectId))
            return TaskDuplicationResult.Forbidden(
                "You have view-only access to this project, so you cannot duplicate tasks.");

        if (source.IsArchived)
            return TaskDuplicationResult.Forbidden(
                "This task is archived, so it cannot be duplicated.");

        var labelIds = await _dbContext.TaskLabels
            .AsNoTracking()
            .Where(tl => tl.TaskId == taskId)
            .Select(tl => tl.LabelId)
            .ToListAsync();

        var checklist = await _dbContext.ChecklistItems
            .AsNoTracking()
            .Where(i => i.TaskId == taskId)
            .OrderBy(i => i.Position)
            .Select(i => i.Title)
            .ToListAsync();

        var subtasks = await _dbContext.Subtasks
            .AsNoTracking()
            .Where(s => s.TaskId == taskId)
            .OrderBy(s => s.Position)
            .Select(s => new { s.Title, s.Description, s.DueDate })
            .ToListAsync();

        var ownsTransaction = _dbContext.Database.CurrentTransaction is null;
        await using var tx = ownsTransaction
            ? await _dbContext.Database.BeginTransactionAsync()
            : null;

        try
        {
            if (source.ColumnWipLimit.HasValue)
            {
                var activeCount = await _dbContext.Tasks
                    .CountAsync(t => t.BoardColumnId == source.BoardColumnId && !t.IsArchived);

                if (activeCount >= source.ColumnWipLimit.Value)
                {
                    return TaskDuplicationResult.Forbidden(
                        $"The \"{source.ColumnName}\" column has reached its WIP limit of {source.ColumnWipLimit.Value}.");
                }
            }

            var next = await _dbContext.Tasks
                .Where(t => t.BoardColumnId == source.BoardColumnId)
                .Select(t => (int?)t.Position)
                .MaxAsync() ?? -1;

            var now = DateTime.UtcNow;
            var title = Prefix + source.Title;
            if (title.Length > MaxTitleLength)
                title = title[..MaxTitleLength];

            var copy = new TaskEntity
            {
                Id = Guid.NewGuid(),
                BoardColumnId = source.BoardColumnId,
                CreatedByUserId = userId,
                Title = title,
                Description = source.Description,
                Priority = source.Priority,
                StartDate = source.StartDate,
                DueDate = source.DueDate,
                EstimatedMinutes = source.EstimatedMinutes,
                Position = next + 1,
                CreatedAt = now,
                CompletedAt = source.IsCompletedColumn ? now : null,
                IsArchived = false
            };

            _dbContext.Tasks.Add(copy);

            foreach (var labelId in labelIds)
            {
                _dbContext.TaskLabels.Add(new TaskLabel
                {
                    Id = Guid.NewGuid(),
                    TaskId = copy.Id,
                    LabelId = labelId,
                    AssignedAt = now
                });
            }

            for (var i = 0; i < checklist.Count; i++)
            {
                _dbContext.ChecklistItems.Add(new ChecklistItem
                {
                    Id = Guid.NewGuid(),
                    TaskId = copy.Id,
                    Title = checklist[i],
                    Position = i,
                    IsCompleted = false,
                    CreatedAt = now
                });
            }

            for (var i = 0; i < subtasks.Count; i++)
            {
                _dbContext.Subtasks.Add(new Subtask
                {
                    Id = Guid.NewGuid(),
                    TaskId = copy.Id,
                    Title = subtasks[i].Title,
                    Description = subtasks[i].Description,
                    DueDate = subtasks[i].DueDate,
                    Position = i,
                    IsCompleted = false,
                    CreatedAt = now
                });
            }

            _dbContext.LogActivity(
                actorUserId: userId,
                workspaceId: source.WorkspaceId,
                projectId: source.ProjectId,
                entityType: ActivityEntityTypes.Task,
                entityId: copy.Id,
                actionType: ActivityActionType.Created,
                description: $"Task \"{copy.Title}\" was created (duplicated from \"{source.Title}\").");

            await _dbContext.SaveChangesAsync();

            if (tx is not null) await tx.CommitAsync();

            return TaskDuplicationResult.Success(copy.Id);
        }
        catch (DbUpdateException)
        {
            return TaskDuplicationResult.Failed(
                "The task could not be duplicated. Please try again.");
        }
    }
}