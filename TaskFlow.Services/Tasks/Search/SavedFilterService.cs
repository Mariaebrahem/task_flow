using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Projects;

namespace TaskFlow.Services.Tasks.Search;

public sealed class SavedFilterService : ISavedFilterService
{
    private const int MaxFilters = 20;
    private const int MaxNameLength = 100;
    private const int MaxTextLength = 200;

    private readonly ApplicationDbContext _dbContext;

    public SavedFilterService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // What is stored. Page is never saved.
    private sealed class Stored
    {
        public string? Text { get; set; }
        public AssigneeMode Assignee { get; set; }
        public string? AssigneeUserId { get; set; }
        public TaskPriority? Priority { get; set; }
        public Guid? LabelId { get; set; }
        public DueFilter Due { get; set; }
        public StateFilter State { get; set; }
        public Guid? ColumnId { get; set; }
        public TaskSort Sort { get; set; }
        public bool Descending { get; set; }
    }

    private async Task<bool> CanReadAsync(Guid projectId, string userId)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(userId))
            return false;

        return await _dbContext.Projects.ReadableBy(userId)
            .AnyAsync(p => p.Id == projectId);
    }

    private IQueryable<SavedFilter> Mine(Guid projectId, string userId) =>
        _dbContext.SavedFilters.Where(f =>
            f.UserId == userId && f.ProjectId == projectId);

    // ---------------------------------------------------------
    // List
    // ---------------------------------------------------------

    public async Task<IReadOnlyList<SavedFilterView>?> ListAsync(
        Guid projectId, string userId)
    {
        if (!await CanReadAsync(projectId, userId)) return null;

        return await Mine(projectId, userId)
            .AsNoTracking()
            .OrderByDescending(f => f.IsDefault)
            .ThenBy(f => f.Name)
            .Select(f => new SavedFilterView
            {
                Id = f.Id,
                Name = f.Name,
                IsDefault = f.IsDefault
            })
            .ToListAsync();
    }

    // ---------------------------------------------------------
    // Save
    // ---------------------------------------------------------

    public async Task<SavedFilterResult> SaveAsync(
        Guid projectId, string userId, string name,
        TaskSearchFilter filter, bool makeDefault)
    {
        if (!await CanReadAsync(projectId, userId))
            return SavedFilterResult.NotFound();

        var trimmed = name?.Trim() ?? string.Empty;

        if (trimmed.Length == 0 || trimmed.Length > MaxNameLength)
            return SavedFilterResult.Invalid(
                "A filter name must be between 1 and 100 characters.");

        filter ??= new TaskSearchFilter();

        var json = JsonSerializer.Serialize(new Stored
        {
            Text = Truncate(filter.Text?.Trim()),
            Assignee = filter.Assignee,
            AssigneeUserId = filter.AssigneeUserId,
            Priority = filter.Priority,
            LabelId = filter.LabelId,
            Due = filter.Due,
            State = filter.State,
            ColumnId = filter.ColumnId,
            Sort = filter.Sort,
            Descending = filter.Descending
        });

        var mine = await Mine(projectId, userId).ToListAsync();
        var lower = trimmed.ToLowerInvariant();
        var existing = mine.FirstOrDefault(
            f => f.Name.ToLowerInvariant() == lower);

        if (existing is null && mine.Count >= MaxFilters)
            return SavedFilterResult.Invalid(
                "You can save at most 20 filters per project. Delete one first.");

        var now = DateTime.UtcNow;

        if (existing is null)
        {
            existing = new SavedFilter
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ProjectId = projectId,
                Name = trimmed,
                IsShared = false,
                CreatedAt = now
            };
            _dbContext.SavedFilters.Add(existing);
            mine.Add(existing);
        }
        else
        {
            existing.UpdatedAt = now;
        }

        existing.FilterDefinitionJson = json;

        if (makeDefault)
        {
            foreach (var other in mine.Where(f => f.Id != existing.Id))
                other.IsDefault = false;

            existing.IsDefault = true;
        }

        return await SaveChangesAsync("The filter could not be saved. Please try again.");
    }

    // ---------------------------------------------------------
    // Get
    // ---------------------------------------------------------

    public async Task<TaskSearchFilter?> GetAsync(
        Guid projectId, Guid filterId, string userId)
    {
        if (!await CanReadAsync(projectId, userId)) return null;

        var json = await Mine(projectId, userId)
            .AsNoTracking()
            .Where(f => f.Id == filterId)
            .Select(f => f.FilterDefinitionJson)
            .SingleOrDefaultAsync();

        return json is null ? null : await ToFilterAsync(json, projectId);
    }

    public async Task<TaskSearchFilter?> GetDefaultAsync(
        Guid projectId, string userId)
    {
        if (!await CanReadAsync(projectId, userId)) return null;

        var json = await Mine(projectId, userId)
            .AsNoTracking()
            .Where(f => f.IsDefault)
            .Select(f => f.FilterDefinitionJson)
            .FirstOrDefaultAsync();

        return json is null ? null : await ToFilterAsync(json, projectId);
    }

    // ---------------------------------------------------------
    // Default / delete
    // ---------------------------------------------------------

    public async Task<SavedFilterResult> SetDefaultAsync(
        Guid projectId, Guid filterId, string userId, bool isDefault)
    {
        if (!await CanReadAsync(projectId, userId))
            return SavedFilterResult.NotFound();

        var mine = await Mine(projectId, userId).ToListAsync();
        var target = mine.FirstOrDefault(f => f.Id == filterId);

        if (target is null) return SavedFilterResult.NotFound();

        foreach (var f in mine) f.IsDefault = false;
        target.IsDefault = isDefault;

        return await SaveChangesAsync("The filter could not be updated. Please try again.");
    }

    public async Task<SavedFilterResult> DeleteAsync(
        Guid projectId, Guid filterId, string userId)
    {
        if (!await CanReadAsync(projectId, userId))
            return SavedFilterResult.NotFound();

        var filter = await Mine(projectId, userId)
            .SingleOrDefaultAsync(f => f.Id == filterId);

        if (filter is null) return SavedFilterResult.NotFound();

        _dbContext.SavedFilters.Remove(filter);

        return await SaveChangesAsync("The filter could not be deleted. Please try again.");
    }

    // ---------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------

    // Reads stored JSON defensively: bad JSON gives an empty filter, unknown
    // enum values and foreign ids are dropped.
    private async Task<TaskSearchFilter> ToFilterAsync(string json, Guid projectId)
    {
        Stored? s;

        try
        {
            s = JsonSerializer.Deserialize<Stored>(json);
        }
        catch (JsonException)
        {
            s = null;
        }

        s ??= new Stored();

        var filter = new TaskSearchFilter
        {
            Text = Truncate(s.Text),
            Assignee = Enum.IsDefined(s.Assignee) ? s.Assignee : AssigneeMode.Any,
            Priority = s.Priority.HasValue && Enum.IsDefined(s.Priority.Value)
                ? s.Priority : null,
            Due = Enum.IsDefined(s.Due) ? s.Due : DueFilter.Any,
            State = Enum.IsDefined(s.State) ? s.State : StateFilter.Open,
            Sort = Enum.IsDefined(s.Sort) ? s.Sort : TaskSort.Manual,
            Descending = s.Descending
        };

        if (filter.Assignee == AssigneeMode.Person &&
            !string.IsNullOrEmpty(s.AssigneeUserId) &&
            await _dbContext.ProjectMembers.AnyAsync(m =>
                m.ProjectId == projectId && m.IsActive &&
                m.UserId == s.AssigneeUserId))
        {
            filter.AssigneeUserId = s.AssigneeUserId;
        }
        else if (filter.Assignee == AssigneeMode.Person)
        {
            filter.Assignee = AssigneeMode.Any;
        }

        if (s.LabelId.HasValue)
        {
            var workspaceId = await _dbContext.Projects
                .Where(p => p.Id == projectId)
                .Select(p => p.Team.WorkspaceId)
                .SingleAsync();

            if (await _dbContext.Labels.AnyAsync(l =>
                    l.Id == s.LabelId.Value && l.WorkspaceId == workspaceId))
                filter.LabelId = s.LabelId;
        }

        if (s.ColumnId.HasValue &&
            await _dbContext.BoardColumns.AnyAsync(c =>
                c.Id == s.ColumnId.Value && c.Board.ProjectId == projectId))
            filter.ColumnId = s.ColumnId;

        return filter;
    }

    private static string? Truncate(string? text) =>
        string.IsNullOrEmpty(text)
            ? null
            : text.Length > MaxTextLength ? text[..MaxTextLength] : text;

    private async Task<SavedFilterResult> SaveChangesAsync(string failureMessage)
    {
        try
        {
            await _dbContext.SaveChangesAsync();
            return SavedFilterResult.Success();
        }
        catch (DbUpdateException)
        {
            return SavedFilterResult.Failed(failureMessage);
        }
    }
}