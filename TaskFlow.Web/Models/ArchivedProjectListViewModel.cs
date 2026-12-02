using TaskFlow.Services.Projects.Models;

namespace TaskFlow.Web.Models;

public sealed class ArchivedProjectListViewModel
{
    public Guid TeamId { get; init; }

    public Guid WorkspaceId { get; init; }

    public string WorkspaceName { get; init; } = string.Empty;

    public string TeamName { get; init; } = string.Empty;

    public IReadOnlyList<ArchivedProjectItem> Projects { get; init; }
        = Array.Empty<ArchivedProjectItem>();
}