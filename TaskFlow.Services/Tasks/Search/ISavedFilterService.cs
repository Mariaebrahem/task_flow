namespace TaskFlow.Services.Tasks.Search;

public interface ISavedFilterService
{
    // Null when the project does not exist or the user cannot read it.
    Task<IReadOnlyList<SavedFilterView>?> ListAsync(Guid projectId, string userId);

    // Same name (ignoring case) replaces the existing filter.
    Task<SavedFilterResult> SaveAsync(
        Guid projectId, string userId, string name,
        TaskSearchFilter filter, bool makeDefault);

    // Null when not found. The filter is sanitised against the project.
    Task<TaskSearchFilter?> GetAsync(Guid projectId, Guid filterId, string userId);

    Task<TaskSearchFilter?> GetDefaultAsync(Guid projectId, string userId);

    Task<SavedFilterResult> SetDefaultAsync(
        Guid projectId, Guid filterId, string userId, bool isDefault);

    Task<SavedFilterResult> DeleteAsync(Guid projectId, Guid filterId, string userId);
}