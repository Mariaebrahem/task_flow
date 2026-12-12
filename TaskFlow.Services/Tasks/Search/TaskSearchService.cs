using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Projects;

namespace TaskFlow.Services.Tasks.Search;

public sealed class TaskSearchService : ITaskSearchService
{
    public const int PageSize = 25;

    private readonly ApplicationDbContext _dbContext;

    public TaskSearchService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TaskSearchResult?> SearchAsync(
        Guid projectId, string userId, TaskSearchFilter filter, Guid? boardId = null)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return null;

        // Every query starts from the access rule.
        var project = await _dbContext.Projects
            .ReadableBy(userId)
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.Name })
            .SingleOrDefaultAsync();

        if (project is null) return null;

        filter ??= new TaskSearchFilter();

        var query = _dbContext.Tasks
            .AsNoTracking()
            .Where(t => !t.IsArchived &&
                        !t.BoardColumn.Board.IsArchived &&
                        t.BoardColumn.Board.ProjectId == projectId);

        string? boardName = null;
        if (boardId.HasValue)
        {
            boardName = await _dbContext.Boards
                .Where(b => b.ProjectId == projectId && b.Id == boardId && !b.IsArchived)
                .Select(b => b.Name)
                .SingleOrDefaultAsync();
            if (boardName is null) return null;
            query = query.Where(t => t.BoardColumn.BoardId == boardId);
        }

        // Text (case-insensitive through the database collation).
        var text = filter.Text?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            query = query.Where(t =>
                t.Title.Contains(text) ||
                (t.Description != null && t.Description.Contains(text)));
        }

        switch (filter.Assignee)
        {
            case AssigneeMode.Me:
                query = query.Where(t => t.Assignees.Any(a => a.UserId == userId));
                break;
            case AssigneeMode.Unassigned:
                query = query.Where(t => !t.Assignees.Any());
                break;
            case AssigneeMode.Person when !string.IsNullOrEmpty(filter.AssigneeUserId):
                var person = filter.AssigneeUserId;
                query = query.Where(t => t.Assignees.Any(a => a.UserId == person));
                break;
        }

        if (filter.Priority.HasValue)
        {
            var priority = filter.Priority.Value;
            query = query.Where(t => t.Priority == priority);
        }

        if (filter.LabelId.HasValue)
        {
            var labelId = filter.LabelId.Value;
            query = query.Where(t => t.TaskLabels.Any(l => l.LabelId == labelId));
        }

        if (filter.ColumnId.HasValue)
        {
            var columnId = filter.ColumnId.Value;
            query = query.Where(t => t.BoardColumnId == columnId);
        }

        switch (filter.State)
        {
            case StateFilter.Open:
                query = query.Where(t => !t.BoardColumn.IsCompleted);
                break;
            case StateFilter.Done:
                query = query.Where(t => t.BoardColumn.IsCompleted);
                break;
        }

        var today = DateTime.UtcNow.Date;
        switch (filter.Due)
        {
            case DueFilter.Overdue:
                query = query.Where(t => t.DueDate != null &&
                    t.DueDate < today && !t.BoardColumn.IsCompleted);
                break;
            case DueFilter.Today:
                query = query.Where(t => t.DueDate != null &&
                    t.DueDate >= today && t.DueDate < today.AddDays(1));
                break;
            case DueFilter.ThisWeek:
                query = query.Where(t => t.DueDate != null &&
                    t.DueDate >= today && t.DueDate < today.AddDays(7));
                break;
            case DueFilter.NoDate:
                query = query.Where(t => t.DueDate == null);
                break;
        }

        var total = await query.CountAsync();

        var desc = filter.Descending;
        var ordered = filter.Sort switch
        {
            TaskSort.DueDate => desc
                ? query.OrderByDescending(t => t.DueDate)
                : query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate),
            TaskSort.Priority => desc
                ? query.OrderBy(t => t.Priority)
                : query.OrderByDescending(t => t.Priority),
            TaskSort.Created => desc
                ? query.OrderByDescending(t => t.CreatedAt)
                : query.OrderBy(t => t.CreatedAt),
            TaskSort.Title => desc
                ? query.OrderByDescending(t => t.Title)
                : query.OrderBy(t => t.Title),
            _ => desc
                ? query.OrderByDescending(t => t.BoardColumn.Position)
                      .ThenByDescending(t => t.Position)
                : query.OrderBy(t => t.BoardColumn.Position)
                      .ThenBy(t => t.Position)
        };

        var page = Math.Max(1, filter.Page);

        var rows = await ordered
            .ThenBy(t => t.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(t => new
            {
                t.Id,
                t.Title,
                BoardName = t.BoardColumn.Board.Name,
                ColumnName = t.BoardColumn.Name,
                t.Priority,
                t.DueDate,
                IsCompleted = t.BoardColumn.IsCompleted,
                Assignees = t.Assignees
                    .Select(a => a.User.FirstName + " " + a.User.LastName)
                    .ToList(),
                Labels = t.TaskLabels
                    .Select(l => new { l.Label.Name, l.Label.Color })
                    .ToList()
            })
            .ToListAsync();

        var workspaceId = await _dbContext.Projects
            .Where(p => p.Id == projectId)
            .Select(p => p.Team.WorkspaceId)
            .SingleAsync();

        var people = await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.IsActive)
            .OrderBy(m => m.User.FirstName)
            .Select(m => new OptionItem
            {
                Value = m.UserId,
                Text = m.User.FirstName + " " + m.User.LastName
            })
            .ToListAsync();

        var labels = await _dbContext.Labels
            .AsNoTracking()
            .Where(l => l.WorkspaceId == workspaceId)
            .OrderBy(l => l.Name)
            .Select(l => new OptionItem { Value = l.Id.ToString(), Text = l.Name })
            .ToListAsync();

        var columns = await _dbContext.BoardColumns
            .AsNoTracking()
            .Where(c => c.Board.ProjectId == projectId && !c.Board.IsArchived &&
                        (!boardId.HasValue || c.BoardId == boardId))
            .OrderBy(c => c.Board.Name).ThenBy(c => c.Position)
            .Select(c => new OptionItem
            {
                Value = c.Id.ToString(),
                Text = c.Board.Name + " / " + c.Name
            })
            .ToListAsync();

        return new TaskSearchResult
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            BoardId = boardId,
            BoardName = boardName,
            TotalCount = total,
            Page = page,
            PageSize = PageSize,
            Rows = rows.Select(r => new TaskSearchRow
            {
                Id = r.Id,
                Title = r.Title,
                BoardName = r.BoardName,
                ColumnName = r.ColumnName,
                Priority = r.Priority,
                DueDate = r.DueDate,
                IsCompleted = r.IsCompleted,
                Assignees = r.Assignees,
                Labels = r.Labels.Select(l => (l.Name, l.Color)).ToList()
            }).ToList(),
            People = people,
            Labels = labels,
            Columns = columns
        };
    }
}
