namespace TaskFlow.Services.Tasks.Search;

public interface ITaskSearchService
{
    // Null when the project does not exist or the user cannot read it.
    Task<TaskSearchResult?> SearchAsync(
        Guid projectId, string userId, TaskSearchFilter filter, Guid? boardId = null);
}
